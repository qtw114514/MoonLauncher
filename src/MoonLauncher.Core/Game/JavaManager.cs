using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    // Java 解析顺序：设置里指定的路径、已下载的官方运行时、自动下载、系统 PATH 探测
    public sealed class JavaManager
    {
        public delegate Task<string> ProbeSystemJavaAsync();

        private readonly IHttpClient _http;
        private readonly string _javaRoot;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly ProbeSystemJavaAsync _systemProbe;
        private readonly RacingDownloader _downloader;
        private readonly bool _validatesSystemMajor;
        private const string CompletionMarker = ".moonlauncher-complete";

        public JavaManager(IHttpClient http, string javaRoot)
            : this(http, javaRoot, null, null)
        {
        }

        public JavaManager(IHttpClient http, string javaRoot, MoonLauncher.Core.Settings.Settings settings, ProbeSystemJavaAsync systemProbe)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (string.IsNullOrEmpty(javaRoot))
            {
                throw new ArgumentNullException("javaRoot");
            }

            _http = http;
            _javaRoot = Path.GetFullPath(javaRoot);
            _settings = settings;
            _validatesSystemMajor = systemProbe == null;
            _systemProbe = systemProbe;
            _downloader = new RacingDownloader(
                OpenStreamAsync,
                settings == null ? null : new Func<int>(() => Math.Max(0, settings.GetInt("download.speedLimitKbps", 0)) * 1024));
        }

        // 返回 java 可执行文件路径；找不到时抛 InvalidOperationException
        public async Task<string> ResolveAsync(VersionInfo version, IProgress<string> stageProgress, CancellationToken cancellationToken)
        {
            if (version == null)
            {
                throw new ArgumentNullException("version");
            }

            cancellationToken.ThrowIfCancellationRequested();

            string forced = _settings != null ? _settings.GetString("launch.javaPath", null) : null;
            if (!string.IsNullOrWhiteSpace(forced))
            {
                string full = forced.Trim().Trim('"');
                try
                {
                    full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(full));
                }
                catch (Exception)
                {
                }

                if (File.Exists(full))
                {
                    return full;
                }

                Log.Warn("launch.javaPath not found: " + full);
            }

            string component = version.JavaComponent;
            if (string.IsNullOrEmpty(component))
            {
                component = ComponentForMajor(version.JavaMajor);
            }

            string runtimeDir = Path.Combine(_javaRoot, component);
            string existing = JavaRuntime.FindExecutable(runtimeDir);
            if (existing != null && File.Exists(Path.Combine(runtimeDir, CompletionMarker)))
            {
                return existing;
            }

            Exception downloadError = null;
            try
            {
                return await DownloadRuntimeAsync(component, version.JavaMajor, stageProgress, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                downloadError = ex;
                Log.Warn("download java runtime failed: " + ex.Message);
            }

            string system = _validatesSystemMajor
                ? await ProbePathJavaAsync(version.JavaMajor).ConfigureAwait(false)
                : await _systemProbe().ConfigureAwait(false);
            if (system != null)
            {
                return system;
            }

            throw new InvalidOperationException(L.Game.JavaNotFound, downloadError);
        }

        private async Task<string> DownloadRuntimeAsync(string component, int major, IProgress<string> stageProgress, CancellationToken cancellationToken)
        {
            if (stageProgress != null)
            {
                stageProgress.Report(L.Game.JavaStageIndex);
            }

            JNode index = await GetJsonFirstWorking(MirrorUrls.JavaRuntimeIndexUrls(_settings), cancellationToken).ConfigureAwait(false);
            string platformKey = JavaRuntime.PlatformKey();
            JNode platform = index != null ? index[platformKey] : null;
            if (platform == null || platform.Type != JNodeType.Object)
            {
                throw new InvalidOperationException("no java runtime for platform " + platformKey);
            }

            JNode entry = PickRuntimeEntry(platform, component, major);
            if (entry == null)
            {
                throw new InvalidOperationException("no java runtime " + component + " for platform " + platformKey);
            }

            string manifestUrl = JsonFields.String(JsonFields.Nav(entry, "manifest"), "url");
            if (string.IsNullOrEmpty(manifestUrl))
            {
                throw new FormatException("java runtime entry has no manifest url");
            }

            if (stageProgress != null)
            {
                stageProgress.Report(L.Game.JavaStageDownload);
            }

            JNode manifest = await GetJsonFirstWorking(
                MirrorUrls.SamePathOnManifestMirrors(manifestUrl, _settings), cancellationToken).ConfigureAwait(false);
            JNode files = JsonFields.Nav(manifest, "files");
            if (files == null || files.Type != JNodeType.Object)
            {
                throw new InvalidDataException("java runtime manifest has no files");
            }

            string runtimeDir = Path.Combine(_javaRoot, component);
            string stagingDir = runtimeDir + ".mltmp";
            TryDeleteDirectory(stagingDir);
            Directory.CreateDirectory(stagingDir);
            try
            {
                var downloads = new List<RuntimeDownload>();
                var links = new List<RuntimeLink>();
                foreach (var pair in files.Properties())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string relative = pair.Key;
                    string target = SafeRuntimePath(stagingDir, relative);
                    JNode item = pair.Value;
                    string type = JsonFields.String(item, "type");
                    if (type == "directory")
                    {
                        Directory.CreateDirectory(target);
                        continue;
                    }

                    if (type == "link")
                    {
                        string linkTarget = JsonFields.String(item, "target");
                        string parent = Path.GetDirectoryName(relative.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty;
                        links.Add(new RuntimeLink
                        {
                            Source = SafeRuntimePath(stagingDir, Path.Combine(parent, linkTarget ?? string.Empty)),
                            Destination = target,
                        });
                        continue;
                    }

                    if (type != "file")
                    {
                        continue;
                    }

                    JNode raw = JsonFields.Nav(JsonFields.Nav(item, "downloads"), "raw");
                    string url = JsonFields.String(raw, "url");
                    if (string.IsNullOrEmpty(url))
                    {
                        throw new InvalidDataException("java runtime file has no raw download: " + relative);
                    }

                    downloads.Add(new RuntimeDownload
                    {
                        File = RemoteFile.Create(
                            target,
                            JsonFields.String(raw, "sha1"),
                            JsonFields.Long(raw, "size", -1),
                            MirrorUrls.SamePathOnManifestMirrors(url, _settings)),
                        Executable = JsonFields.Bool(item, "executable", false),
                    });
                }

                await DownloadRuntimeFiles(downloads, cancellationToken).ConfigureAwait(false);
                MaterializeLinks(links);
                string executable = JavaRuntime.FindExecutable(stagingDir);
                if (executable == null)
                {
                    throw new InvalidDataException("java runtime manifest has no executable");
                }

                File.WriteAllText(Path.Combine(stagingDir, CompletionMarker), "ok");
                TryDeleteDirectory(runtimeDir);
                Directory.Move(stagingDir, runtimeDir);
                string result = Path.Combine(runtimeDir, executable.Substring(stagingDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                Log.Info("java runtime ready: " + result);
                return result;
            }
            catch
            {
                TryDeleteDirectory(stagingDir);
                throw;
            }
        }

        private async Task DownloadRuntimeFiles(List<RuntimeDownload> downloads, CancellationToken cancellationToken)
        {
            int threads = _settings == null ? 8 : Math.Max(1, Math.Min(32, _settings.GetInt("download.threads", 8)));
            int next = -1;
            var workers = new List<Task>();
            for (int i = 0; i < Math.Min(threads, downloads.Count); i++)
            {
                workers.Add(Task.Run(async () =>
                {
                    while (true)
                    {
                        int index = Interlocked.Increment(ref next);
                        if (index >= downloads.Count)
                        {
                            return;
                        }

                        RuntimeDownload item = downloads[index];
                        RemoteFile file = item.File;
                        await _downloader.DownloadAsync(file.Urls, file.LocalPath, file.Sha1, file.Size, null, cancellationToken).ConfigureAwait(false);
                        if (item.Executable)
                        {
                            PlatformInfo.SetExecutable(file.LocalPath);
                        }
                    }
                }));
            }

            await Task.WhenAll(workers).ConfigureAwait(false);
        }

        private async Task<Stream> OpenStreamAsync(string url, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] bytes = await _http.GetBytesAsync(url).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new MemoryStream(bytes, false);
        }

        private static string SafeRuntimePath(string root, string relative)
        {
            if (string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative))
            {
                throw new InvalidDataException("unsafe java runtime path");
            }

            string fullRoot = Path.GetFullPath(root);
            string target = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(fullRoot + Path.DirectorySeparatorChar, PlatformInfo.PathComparison))
            {
                throw new InvalidDataException("unsafe java runtime path: " + relative);
            }

            return target;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private static void MaterializeLinks(List<RuntimeLink> links)
        {
            var pending = new List<RuntimeLink>(links);
            for (int pass = 0; pass < links.Count && pending.Count > 0; pass++)
            {
                int copied = 0;
                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    RuntimeLink link = pending[i];
                    if (!File.Exists(link.Source))
                    {
                        continue;
                    }

                    string parent = Path.GetDirectoryName(link.Destination);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        Directory.CreateDirectory(parent);
                    }
                    if (!string.Equals(Path.GetFullPath(link.Source), Path.GetFullPath(link.Destination), PlatformInfo.PathComparison))
                    {
                        File.Copy(link.Source, link.Destination, true);
                    }

                    pending.RemoveAt(i);
                    copied++;
                }

                if (copied == 0)
                {
                    break;
                }
            }

            if (pending.Count > 0)
            {
                throw new InvalidDataException("java runtime link target is missing: " + pending[0].Source);
            }
        }

        private sealed class RuntimeDownload
        {
            public RemoteFile File { get; set; }
            public bool Executable { get; set; }
        }

        private sealed class RuntimeLink
        {
            public string Source { get; set; }
            public string Destination { get; set; }
        }

        // 指定组件优先；没有组件条目时按主版本号在 java-runtime-* / jre-* 里找版本号最高的
        private static JNode PickRuntimeEntry(JNode platform, string component, int major)
        {
            JNode byName = JsonFields.Nav(platform, component);
            JNode entry = FirstEntryWithManifest(byName);
            if (entry != null)
            {
                return entry;
            }

            JNode best = null;
            string bestVersion = null;
            foreach (var pair in platform.Properties())
            {
                if (pair.Key.EndsWith("-snapshot", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                bool isRuntime = pair.Key.StartsWith("java-runtime", StringComparison.OrdinalIgnoreCase)
                    || pair.Key.StartsWith("jre", StringComparison.OrdinalIgnoreCase);
                if (!isRuntime)
                {
                    continue;
                }

                JNode candidate = FirstEntryWithManifest(pair.Value);
                string name = JsonFields.String(JsonFields.Nav(candidate, "version"), "name");
                if (candidate == null || JavaRuntime.ParseMajor(name) != major)
                {
                    continue;
                }

                if (best == null || string.CompareOrdinal(name, bestVersion) > 0)
                {
                    best = candidate;
                    bestVersion = name;
                }
            }

            return best;
        }

        private static JNode FirstEntryWithManifest(JNode array)
        {
            if (array == null || array.Type != JNodeType.Array)
            {
                return null;
            }

            for (int i = 0; i < array.Count; i++)
            {
                JNode entry = array.Get(i);
                if (JsonFields.String(JsonFields.Nav(entry, "manifest"), "url") != null)
                {
                    return entry;
                }
            }

            return null;
        }

        private static string ComponentForMajor(int major)
        {
            if (major <= 8)
            {
                return "jre-legacy";
            }

            if (major <= 16)
            {
                return "java-runtime-alpha";
            }

            if (major <= 17)
            {
                return "java-runtime-beta";
            }

            return "java-runtime-gamma";
        }

        private async Task<JNode> GetJsonFirstWorking(IList<string> urls, CancellationToken cancellationToken)
        {
            string text = await GetStringFirstWorking(urls, cancellationToken).ConfigureAwait(false);
            return JNode.Parse(text);
        }

        internal static bool IsCompatibleVersion(string version, int requiredMajor)
        {
            int actual = JavaRuntime.ParseMajor(version);
            return requiredMajor <= 0 || actual == requiredMajor;
        }

        private async Task<string> GetStringFirstWorking(IList<string> urls, CancellationToken cancellationToken)
        {
            Exception lastError = null;
            foreach (string url in urls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await _http.GetStringAsync(url).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        // 只在兜底时调用：扫 PATH 里的 java，跑 -version 确认可用，结果记日志
        private static async Task<string> ProbePathJavaAsync(int requiredMajor)
        {
            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            string pathVariable = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(pathVariable))
            {
                return null;
            }

            foreach (string rawDir in pathVariable.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(rawDir))
                {
                    continue;
                }

                try
                {
                    string dir = Environment.ExpandEnvironmentVariables(rawDir.Trim().Trim('"'));
                    string exe = Path.Combine(dir, consoleExe);
                    if (!File.Exists(exe))
                    {
                        continue;
                    }

                    string version = await ProbeVersionAsync(exe).ConfigureAwait(false);
                    if (!IsCompatibleVersion(version, requiredMajor))
                    {
                        Log.Warn("ignore incompatible java " + exe + ": " + version);
                        continue;
                    }

                    Log.Info("java from PATH: " + exe + " (version " + version + ")");
                    if (PlatformInfo.IsWindows)
                    {
                        string windowed = Path.Combine(dir, "javaw.exe");
                        if (File.Exists(windowed))
                        {
                            return windowed;
                        }
                    }

                    return exe;
                }
                catch (Exception)
                {
                }
            }

            return null;
        }

        private static async Task<string> ProbeVersionAsync(string exe)
        {
            try
            {
                var startInfo = new ProcessStartInfo(exe, "-version")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                };
                using (var process = new Process { StartInfo = startInfo })
                {
                    var output = new StringBuilder();
                    DataReceivedEventHandler handler = (sender, args) =>
                    {
                        if (args.Data != null)
                        {
                            lock (output)
                            {
                                output.AppendLine(args.Data);
                            }
                        }
                    };
                    process.ErrorDataReceived += handler;
                    process.OutputDataReceived += handler;
                    process.Start();
                    process.BeginErrorReadLine();
                    process.BeginOutputReadLine();

                    // 5s 跑不出版本号视为不可用
                    bool exited = await Task.Run(() => process.WaitForExit(5000)).ConfigureAwait(false);
                    if (!exited)
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch (Exception)
                        {
                        }

                        Log.Warn("java -version timed out: " + exe);
                        return null;
                    }

                    process.WaitForExit();
                    string text;
                    lock (output)
                    {
                        text = output.ToString();
                    }

                    return ExtractVersionText(text);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("probe java failed " + exe + ": " + ex.Message);
                return null;
            }
        }

        private static string ExtractVersionText(string output)
        {
            const string marker = "version \"";
            int start = output.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0)
            {
                return null;
            }

            start += marker.Length;
            int end = output.IndexOf('"', start);
            if (end <= start)
            {
                return null;
            }

            return output.Substring(start, end - start);
        }
    }
}
