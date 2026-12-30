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
        private readonly Downloader _downloader;
        private readonly object _runtimeGateSync = new object();
        private readonly Dictionary<string, SemaphoreSlim> _runtimeGates = new Dictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);
        private readonly bool _validatesSystemMajor;
        private const string CompletionMarker = ".moonlauncher-complete";
        private const string RuntimeManifestFile = ".moonlauncher-manifest.json";

        public JavaManager(IHttpClient http, Downloader downloader, string javaRoot)
            : this(http, downloader, javaRoot, null, null)
        {
        }

        public JavaManager(IHttpClient http, Downloader downloader, string javaRoot, MoonLauncher.Core.Settings.Settings settings, ProbeSystemJavaAsync systemProbe)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (downloader == null)
            {
                throw new ArgumentNullException("downloader");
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
            _downloader = downloader;
        }

        internal Func<string, Task<string>> ProbeVersionOverride { get; set; }

        public async Task<string> ResolveAsync(
            VersionInfo version,
            IProgress<string> stageProgress,
            CancellationToken cancellationToken,
            IProgress<DownloadProgress> downloadProgress = null,
            Action checkpoint = null,
            bool respectForcedPath = true,
            bool verifyRuntimeContent = false,
            string forcedJavaPath = null,
            bool mojangOnly = false)
        {
            if (version == null)
            {
                throw new ArgumentNullException("version");
            }

            cancellationToken.ThrowIfCancellationRequested();

            string forced = !string.IsNullOrWhiteSpace(forcedJavaPath)
                ? forcedJavaPath
                : (respectForcedPath && _settings != null ? _settings.GetString("launch.javaPath", null) : null);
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

                if (Directory.Exists(full))
                {
                    full = JavaRuntime.FindExecutable(full);
                }

                if (string.IsNullOrEmpty(full) || !File.Exists(full))
                {
                    throw new InvalidOperationException(string.Format(L.Game.JavaPathInvalid, forced));
                }

                string probed = await ProbeForcedJavaAsync(full).ConfigureAwait(false);
                if (string.IsNullOrEmpty(probed))
                {
                    throw new InvalidOperationException(string.Format(L.Game.JavaPathInvalid, full));
                }

                EnsureCompatibleVersion(probed, version.JavaMajor, version.JavaMaxMajor);
                return full;
            }

            string component = version.JavaComponent;
            if (string.IsNullOrEmpty(component))
            {
                component = ComponentForMajor(version.JavaMajor);
            }

            string runtimeDir = GetRuntimeDirectory(component);
            string existing = await FindReusableRuntimeAsync(runtimeDir, version.JavaMajor, version.JavaMaxMajor, verifyRuntimeContent).ConfigureAwait(false);
            if (existing != null)
            {
                return existing;
            }

            if (!mojangOnly)
            {
                if (!_validatesSystemMajor)
                {
                    string custom = await _systemProbe().ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(custom))
                    {
                        return custom;
                    }
                }
                else
                {
                    string local = await FindBestLocalJavaAsync(version.JavaMajor, version.JavaMaxMajor).ConfigureAwait(false);
                    if (local != null)
                    {
                        return local;
                    }
                }

                try
                {
                    return await DownloadZuluExclusiveAsync(version.JavaMajor, version.JavaMaxMajor, stageProgress, cancellationToken, downloadProgress, checkpoint).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception zuluError)
                {
                    Log.Warn("download zulu java failed, falling back to mojang runtime: " + zuluError.Message);
                }
            }

            try
            {
                return await DownloadRuntimeExclusiveAsync(component, version.JavaMajor, version.JavaMaxMajor, stageProgress, cancellationToken, downloadProgress, checkpoint, verifyRuntimeContent).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("download java runtime failed: " + ex.Message);
                throw new InvalidOperationException(L.Game.JavaNotFound, ex);
            }
        }

        internal async Task<string> DownloadZuluExclusiveAsync(
            int major,
            int maxMajor,
            IProgress<string> stageProgress,
            CancellationToken cancellationToken,
            IProgress<DownloadProgress> downloadProgress = null,
            Action checkpoint = null)
        {
            string key = "zulu-" + major;
            SemaphoreSlim gate;
            lock (_runtimeGateSync)
            {
                if (!_runtimeGates.TryGetValue(key, out gate))
                {
                    gate = new SemaphoreSlim(1, 1);
                    _runtimeGates[key] = gate;
                }
            }

            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var zulu = new ZuluJavaDownloader(_http, _downloader, _settings, _javaRoot);
                string cached = zulu.FindReusableExecutable(major);
                if (cached != null)
                {
                    string cachedVersion = await ProbeForcedJavaAsync(cached).ConfigureAwait(false);
                    if (IsCompatibleVersion(cachedVersion, major, maxMajor))
                    {
                        return cached;
                    }
                }

                string downloaded = await zulu.DownloadAsync(major, stageProgress, downloadProgress, checkpoint, cancellationToken).ConfigureAwait(false);
                string probed = await ProbeForcedJavaAsync(downloaded).ConfigureAwait(false);
                EnsureCompatibleVersion(probed, major, maxMajor);
                return downloaded;
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<string> DownloadRuntimeExclusiveAsync(
            string component,
            int major,
            int maxMajor,
            IProgress<string> stageProgress,
            CancellationToken cancellationToken,
            IProgress<DownloadProgress> downloadProgress,
            Action checkpoint,
            bool verifyRuntimeContent)
        {
            SemaphoreSlim gate;
            lock (_runtimeGateSync)
            {
                if (!_runtimeGates.TryGetValue(component, out gate))
                {
                    gate = new SemaphoreSlim(1, 1);
                    _runtimeGates[component] = gate;
                }
            }

            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                string runtimeDir = GetRuntimeDirectory(component);
                string existing = await FindReusableRuntimeAsync(runtimeDir, major, maxMajor, verifyRuntimeContent).ConfigureAwait(false);
                if (existing != null)
                {
                    return existing;
                }

                return await DownloadRuntimeAsync(component, major, stageProgress, cancellationToken, downloadProgress, checkpoint).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<string> FindReusableRuntimeAsync(string runtimeDir, int major, int maxMajor, bool verifyRuntimeContent)
        {
            string executable = FindValidCachedExecutable(runtimeDir, verifyRuntimeContent);
            if (executable == null)
            {
                return null;
            }

            string probed;
            try
            {
                probed = await ProbeForcedJavaAsync(executable).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Warn("probe cached java failed " + executable + ": " + ex.Message);
                return null;
            }

            if (string.IsNullOrEmpty(probed) || !IsCompatibleVersion(probed, major, maxMajor))
            {
                Log.Warn("ignore incompatible cached java " + executable + ": " + probed);
                return null;
            }

            return executable;
        }

        private static string FindValidCachedExecutable(string runtimeDir, bool verifyRuntimeContent)
        {
            try
            {
                if (!File.Exists(Path.Combine(runtimeDir, CompletionMarker)))
                {
                    return null;
                }

                string manifestPath = Path.Combine(runtimeDir, RuntimeManifestFile);
                if (!File.Exists(manifestPath))
                {
                    return null;
                }

                JNode files = JsonFields.Nav(JNode.Parse(File.ReadAllText(manifestPath)), "files");
                if (files == null || files.Type != JNodeType.Object)
                {
                    return null;
                }

                foreach (var pair in files.Properties())
                {
                    string relative = pair.Key;
                    string target = SafeRuntimePath(runtimeDir, relative);
                    JNode item = pair.Value;
                    string type = JsonFields.String(item, "type");
                    if (type == "directory")
                    {
                        if (!Directory.Exists(target))
                        {
                            return null;
                        }

                        continue;
                    }

                    if (type == "link")
                    {
                        string linkTarget = JsonFields.String(item, "target");
                        string parent = Path.GetDirectoryName(relative.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty;
                        string source = SafeRuntimePath(runtimeDir, Path.Combine(parent, linkTarget ?? string.Empty));
                        if (!File.Exists(source) || !File.Exists(target))
                        {
                            return null;
                        }

                        continue;
                    }

                    if (type != "file")
                    {
                        continue;
                    }

                    JNode raw = JsonFields.Nav(JsonFields.Nav(item, "downloads"), "raw");
                    var download = new DownloadItem
                    {
                        LocalPath = target,
                        Sha1 = JsonFields.String(raw, "sha1"),
                        Size = JsonFields.Long(raw, "size", -1),
                    };
                    if (!download.IsValid(true, verifyRuntimeContent))
                    {
                        return null;
                    }
                }

                return JavaRuntime.FindExecutable(runtimeDir);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private async Task<string> DownloadRuntimeAsync(
            string component,
            int major,
            IProgress<string> stageProgress,
            CancellationToken cancellationToken,
            IProgress<DownloadProgress> downloadProgress,
            Action checkpoint)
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

            string runtimeDir = GetRuntimeDirectory(component);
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

                await DownloadRuntimeFiles(downloads, stageProgress, cancellationToken, downloadProgress, checkpoint).ConfigureAwait(false);
                MaterializeLinks(links);
                string executable = JavaRuntime.FindExecutable(stagingDir);
                if (executable == null)
                {
                    throw new InvalidDataException("java runtime manifest has no executable");
                }

                File.WriteAllText(Path.Combine(stagingDir, RuntimeManifestFile), manifest.Serialize());
                File.WriteAllText(Path.Combine(stagingDir, CompletionMarker), "ok");
                ReplaceDirectoryAtomically(stagingDir, runtimeDir);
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

        private async Task DownloadRuntimeFiles(
            List<RuntimeDownload> downloads,
            IProgress<string> stageProgress,
            CancellationToken cancellationToken,
            IProgress<DownloadProgress> downloadProgress,
            Action checkpoint)
        {
            var items = new List<DownloadItem>();
            for (int i = 0; i < downloads.Count; i++)
            {
                items.Add(GameDownloadOptions.ToItem(downloads[i].File));
            }

            DownloadOptions options = OptionsFor(checkpoint);
            options.OnOfflineWaitChanged = waiting =>
            {
                if (stageProgress != null)
                {
                    stageProgress.Report(waiting ? L.Game.StageWaitingNetwork : L.Game.JavaStageDownload);
                }
            };
            Downloader downloader = _downloader.CreateIsolated();
            Action<DownloadProgress> forward = downloadProgress == null
                ? (Action<DownloadProgress>)null
                : downloadProgress.Report;
            if (forward != null)
            {
                downloader.ProgressChanged += forward;
            }

            try
            {
                await downloader.RunAsync(items, options, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (forward != null)
                {
                    downloader.ProgressChanged -= forward;
                }
            }

            for (int i = 0; i < downloads.Count; i++)
            {
                if (downloads[i].Executable)
                {
                    PlatformInfo.SetExecutable(downloads[i].File.LocalPath);
                }
            }
        }

        private DownloadOptions OptionsFor(Action checkpoint)
        {
            DownloadOptions options = GameDownloadOptions.Create(_settings);
            options.Checkpoint = checkpoint;
            return options;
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

        private static void ReplaceDirectoryAtomically(string stagingDir, string targetDir)
        {
            string parent = Path.GetDirectoryName(targetDir);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            string backupDir = null;
            if (Directory.Exists(targetDir))
            {
                backupDir = targetDir + ".old-" + Guid.NewGuid().ToString("N");
                Directory.Move(targetDir, backupDir);
            }

            try
            {
                Directory.Move(stagingDir, targetDir);
            }
            catch
            {
                if (backupDir != null && Directory.Exists(backupDir) && !Directory.Exists(targetDir))
                {
                    try
                    {
                        Directory.Move(backupDir, targetDir);
                    }
                    catch
                    {
                    }
                }

                throw;
            }

            if (backupDir != null)
            {
                TryDeleteDirectory(backupDir);
            }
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
                if (candidate == null)
                {
                    continue;
                }

                string name = JsonFields.String(JsonFields.Nav(candidate, "version"), "name");
                if (JavaRuntime.ParseMajor(name) != major)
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

            if (major <= 20)
            {
                return "java-runtime-gamma";
            }

            if (major <= 24)
            {
                return "java-runtime-delta";
            }

            return "java-runtime-epsilon";
        }

        private string GetRuntimeDirectory(string component)
        {
            if (string.IsNullOrWhiteSpace(component)
                || component.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || component.IndexOf('/') >= 0
                || component.IndexOf('\\') >= 0
                || component.IndexOf(':') >= 0)
            {
                throw new InvalidDataException("invalid java runtime component: " + component);
            }

            return SafeRuntimePath(_javaRoot, component);
        }

        private async Task<JNode> GetJsonFirstWorking(IList<string> urls, CancellationToken cancellationToken)
        {
            Exception lastError = null;
            foreach (string url in urls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    string text = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                    return JNode.Parse(text);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        internal static bool IsCompatibleVersion(string version, int requiredMajor)
        {
            return IsCompatibleVersion(version, requiredMajor, 0);
        }

        internal static bool IsCompatibleVersion(string version, int requiredMajor, int maxMajor)
        {
            int actual = JavaRuntime.ParseMajor(version);
            if (actual <= 0 || (requiredMajor > 0 && actual < requiredMajor))
            {
                return false;
            }

            return maxMajor <= 0 || actual <= maxMajor;
        }

        private static void EnsureCompatibleVersion(string version, int requiredMajor, int maxMajor)
        {
            if (IsCompatibleVersion(version, requiredMajor, maxMajor))
            {
                return;
            }

            int actual = JavaRuntime.ParseMajor(version);
            if (maxMajor > 0 && actual > maxMajor)
            {
                throw new InvalidOperationException(string.Format(L.Game.JavaVersionTooNew, version, maxMajor));
            }

            throw new InvalidOperationException(string.Format(L.Game.JavaVersionIncompatible, version, requiredMajor));
        }

        private async Task<string> GetStringFirstWorking(IList<string> urls, CancellationToken cancellationToken)
        {
            Exception lastError = null;
            foreach (string url in urls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private Task<string> ProbeForcedJavaAsync(string exePath)
        {
            return ProbeConsoleVersionAsync(exePath, ProbeVersionOverride);
        }

        private static Task<string> ProbeConsoleVersionAsync(string exePath, Func<string, Task<string>> probeOverride)
        {
            if (probeOverride != null)
            {
                return probeOverride(exePath);
            }

            string probeExe = exePath;
            if (PlatformInfo.IsWindows
                && string.Equals(Path.GetFileName(exePath), "javaw.exe", StringComparison.OrdinalIgnoreCase))
            {
                string consoleSibling = Path.Combine(Path.GetDirectoryName(exePath) ?? string.Empty, "java.exe");
                if (File.Exists(consoleSibling))
                {
                    probeExe = consoleSibling;
                }
            }

            return ProbeVersionAsync(probeExe);
        }

        internal static Func<string> PathVariableOverride { get; set; }

        internal static Func<string, Task<string>> InstallProbeOverride { get; set; }

        private sealed class LocalJavaCandidate
        {
            public string Path { get; set; }
            public string Version { get; set; }
            public int Major { get; set; }
        }

        private static List<KeyValuePair<string, string>> EnumerateLocalJavaFiles()
        {
            var pairs = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>(PlatformInfo.PathComparison == StringComparison.OrdinalIgnoreCase
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal);
            string consoleName = PlatformInfo.IsWindows ? "java.exe" : "java";
            string pathVariable = PathVariableOverride != null
                ? PathVariableOverride()
                : Environment.GetEnvironmentVariable("PATH");
            var dirs = new List<string>();
            if (!string.IsNullOrEmpty(pathVariable))
            {
                foreach (string rawDir in pathVariable.Split(Path.PathSeparator))
                {
                    if (!string.IsNullOrWhiteSpace(rawDir))
                    {
                        dirs.Add(Environment.ExpandEnvironmentVariables(rawDir.Trim().Trim('"')));
                    }
                }
            }

            IList<string> homes = JavaInstallLocator.EnumerateCandidateHomes();
            for (int i = 0; i < homes.Count; i++)
            {
                dirs.Add(Path.Combine(homes[i], "bin"));
            }

            for (int i = 0; i < dirs.Count; i++)
            {
                try
                {
                    string dir = dirs[i];
                    if (PlatformInfo.IsWindows
                        && dir.IndexOf(@"\Common Files\Oracle\Java\", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    string consoleExe = Path.Combine(dir, consoleName);
                    if (!File.Exists(consoleExe))
                    {
                        continue;
                    }

                    string launchExe = consoleExe;
                    if (PlatformInfo.IsWindows)
                    {
                        string windowed = Path.Combine(dir, "javaw.exe");
                        if (File.Exists(windowed))
                        {
                            launchExe = windowed;
                        }
                    }

                    string key = Path.GetFullPath(launchExe);
                    if (seen.Add(key))
                    {
                        pairs.Add(new KeyValuePair<string, string>(consoleExe, launchExe));
                    }
                }
                catch (Exception)
                {
                }
            }

            return pairs;
        }

        private async Task<List<LocalJavaCandidate>> ProbeLocalJavaAsync()
        {
            var result = new List<LocalJavaCandidate>();
            List<KeyValuePair<string, string>> files = EnumerateLocalJavaFiles();
            for (int i = 0; i < files.Count; i++)
            {
                try
                {
                    string version = await ProbeConsoleVersionAsync(files[i].Key, ProbeVersionOverride).ConfigureAwait(false);
                    int major = JavaRuntime.ParseMajor(version);
                    if (major <= 0)
                    {
                        continue;
                    }

                    result.Add(new LocalJavaCandidate
                    {
                        Path = files[i].Value,
                        Version = version,
                        Major = major,
                    });
                }
                catch (Exception ex)
                {
                    Log.Warn("probe local java failed " + files[i].Key + ": " + ex.Message);
                }
            }

            return result;
        }

        internal async Task<IList<JavaRuntimeOption>> ScanLocalJavaAsync()
        {
            List<LocalJavaCandidate> candidates = await ProbeLocalJavaAsync().ConfigureAwait(false);
            var options = new List<JavaRuntimeOption>();
            for (int i = 0; i < candidates.Count; i++)
            {
                options.Add(new JavaRuntimeOption("Java " + candidates[i].Major.ToString(), candidates[i].Path));
            }

            return options;
        }

        private async Task<string> FindBestLocalJavaAsync(int requiredMajor, int maxMajor)
        {
            List<LocalJavaCandidate> candidates = await ProbeLocalJavaAsync().ConfigureAwait(false);
            LocalJavaCandidate best = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                LocalJavaCandidate candidate = candidates[i];
                if (!IsCompatibleVersion(candidate.Version, requiredMajor, maxMajor))
                {
                    Log.Warn("ignore incompatible java " + candidate.Path + ": " + candidate.Version);
                    continue;
                }

                if (best == null
                    || candidate.Major < best.Major
                    || (candidate.Major == best.Major && string.CompareOrdinal(candidate.Version, best.Version) > 0))
                {
                    best = candidate;
                }
            }

            if (best != null)
            {
                Log.Info("selected local java: " + best.Path + " (version " + best.Version + ")");
            }

            return best == null ? null : best.Path;
        }

        internal Task<string> ProbeJavaVersionAsync(string exePath)
        {
            return ProbeForcedJavaAsync(exePath);
        }

        public static async Task<JavaRuntimeOption> ResolveInstallDirectoryAsync(string directory)
        {
            if (string.IsNullOrEmpty(directory))
            {
                return null;
            }

            string executable = JavaRuntime.FindExecutable(directory);
            if (executable == null)
            {
                return null;
            }

            string version = await ProbeConsoleVersionAsync(executable, InstallProbeOverride).ConfigureAwait(false);
            int major = JavaRuntime.ParseMajor(version);
            if (string.IsNullOrEmpty(version) || major <= 0)
            {
                return null;
            }

            return new JavaRuntimeOption("Java " + major.ToString(), executable);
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
