using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Ui.Maintenance
{
    public sealed class MaintenanceService : IMaintenanceService
    {
        public const int RecentLogLineCount = 500;
        private static readonly TimeSpan TempFileGracePeriod = TimeSpan.FromMinutes(10);

        private const string OfficialManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
        private const string BmclapiManifestUrl = "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json";
        private const string McimSearchUrl = "https://mod.mcimirror.top/modrinth/v2/search?limit=1&query=sodium";

        private readonly IHttpClient _http;
        private readonly CrashAnalyzer _crashAnalyzer;
        private readonly string _gameDir;

        public MaintenanceService(IHttpClient http)
            : this(http, new CrashAnalyzer(), AppPaths.ConfigDir)
        {
        }

        public MaintenanceService(IHttpClient http, CrashAnalyzer crashAnalyzer, string dataDirectory)
            : this(http, crashAnalyzer, dataDirectory, AppPaths.GameDir)
        {
        }

        public MaintenanceService(IHttpClient http, CrashAnalyzer crashAnalyzer, string dataDirectory, string gameDir)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (crashAnalyzer == null)
            {
                throw new ArgumentNullException("crashAnalyzer");
            }

            if (string.IsNullOrWhiteSpace(dataDirectory))
            {
                throw new ArgumentNullException("dataDirectory");
            }

            if (string.IsNullOrWhiteSpace(gameDir))
            {
                throw new ArgumentNullException("gameDir");
            }

            _http = http;
            _crashAnalyzer = crashAnalyzer;
            _gameDir = Path.GetFullPath(gameDir);
            DataDirectory = Path.GetFullPath(dataDirectory);
        }

        public string DataDirectory { get; private set; }

        public Task<string> ReadLauncherLogAsync()
        {
            return Task.Run(() => ReadLauncherLog());
        }

        public Task<string> ReadLatestGameLogAsync()
        {
            return Task.Run(() => ReadLatestGameLog());
        }

        private string ReadLatestGameLog()
        {
            var candidates = new List<string>();
            CollectGameLogCandidates(Path.Combine(_gameDir, "logs"), candidates);
            string versionsDir = Path.Combine(_gameDir, "versions");
            try
            {
                if (Directory.Exists(versionsDir))
                {
                    string[] instanceDirs = Directory.GetDirectories(versionsDir);
                    for (int i = 0; i < instanceDirs.Length; i++)
                    {
                        CollectGameLogCandidates(Path.Combine(instanceDirs[i], "logs"), candidates);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            candidates.Sort((left, right) => GetLastWriteTimeUtc(right).CompareTo(GetLastWriteTimeUtc(left)));
            for (int i = 0; i < candidates.Count; i++)
            {
                try
                {
                    string text = CrashLogExporter.ReadTail(candidates[i], MaxLauncherLogTailBytes);
                    if (text != null)
                    {
                        return text;
                    }
                }
                catch (Exception)
                {
                }
            }

            return string.Empty;
        }

        private static void CollectGameLogCandidates(string logsDir, List<string> candidates)
        {
            try
            {
                if (!Directory.Exists(logsDir))
                {
                    return;
                }

                string[] launchLogs = Directory.GetFiles(logsDir, "ml-launch-*.log");
                for (int i = 0; i < launchLogs.Length; i++)
                {
                    candidates.Add(launchLogs[i]);
                }

                string latest = Path.Combine(logsDir, "latest.log");
                if (File.Exists(latest))
                {
                    candidates.Add(latest);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static DateTime GetLastWriteTimeUtc(string path)
        {
            try
            {
                return File.GetLastWriteTimeUtc(path);
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        public IList<string> ListCrashReports()
        {
            var files = new List<FileInfo>();
            var seen = new HashSet<string>(PlatformInfo.PathComparer);
            CollectCrashReports(Path.Combine(_gameDir, "crash-reports"), files, seen);
            string versionsDir = Path.Combine(_gameDir, "versions");
            try
            {
                if (Directory.Exists(versionsDir))
                {
                    string[] instanceDirs = Directory.GetDirectories(versionsDir);
                    for (int i = 0; i < instanceDirs.Length; i++)
                    {
                        CollectCrashReports(Path.Combine(instanceDirs[i], "crash-reports"), files, seen);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            files.Sort((left, right) => right.LastWriteTimeUtc.CompareTo(left.LastWriteTimeUtc));
            var result = new List<string>();
            for (int i = 0; i < files.Count && i < 20; i++)
            {
                result.Add(files[i].FullName);
            }

            return result;
        }

        private static void CollectCrashReports(string directory, List<FileInfo> files, HashSet<string> seen)
        {
            try
            {
                if (!Directory.Exists(directory))
                {
                    return;
                }

                string[] patterns = { "*.txt", "*.log" };
                for (int p = 0; p < patterns.Length; p++)
                {
                    string[] paths = Directory.GetFiles(directory, patterns[p]);
                    for (int i = 0; i < paths.Length; i++)
                    {
                        string fullPath = Path.GetFullPath(paths[i]);
                        if (seen.Add(fullPath))
                        {
                            files.Add(new FileInfo(fullPath));
                        }
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public Task<CrashReport> AnalyzeCrashAsync(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentNullException("filePath");
            }

            return Task.Run(() =>
            {
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    string text = reader.ReadToEnd();
                    CrashReport report = _crashAnalyzer.Analyze(text);
                    report.SourceLogName = Path.GetFileName(filePath);
                    report.LogText = text;
                    return report;
                }
            });
        }

        public Task<CacheCleanupResult> CleanCacheAsync()
        {
            return Task.Run(() => CleanCache());
        }

        public Task<IList<SourceConnectivityResult>> TestSourcesAsync()
        {
            var requests = new List<Task<SourceConnectivityResult>>
            {
                TestSourceAsync(L.More.OfficialSourceName, OfficialManifestUrl),
                TestSourceAsync("BMCLAPI", BmclapiManifestUrl),
                TestSourceAsync("MCIM", McimSearchUrl),
            };
            return AwaitSources(requests);
        }

        private static async Task<IList<SourceConnectivityResult>> AwaitSources(List<Task<SourceConnectivityResult>> requests)
        {
            SourceConnectivityResult[] results = await Task.WhenAll(requests).ConfigureAwait(false);
            return new List<SourceConnectivityResult>(results);
        }

        private async Task<SourceConnectivityResult> TestSourceAsync(string name, string url)
        {
            var result = new SourceConnectivityResult { SourceName = name, Url = url };
            var stopwatch = Stopwatch.StartNew();
            try
            {
                await _http.GetStringAsync(url).ConfigureAwait(false);
                result.IsReachable = true;
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            finally
            {
                stopwatch.Stop();
                result.LatencyMilliseconds = stopwatch.ElapsedMilliseconds;
            }

            return result;
        }

        private const int MaxLauncherLogTailBytes = 256 * 1024;

        private string ReadLauncherLog()
        {
            string path = Path.Combine(DataDirectory, "logs", "launcher.log");
            if (!File.Exists(path))
            {
                return string.Empty;
            }

            var lines = new Queue<string>(RecentLogLineCount);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool sought = false;
                if (stream.Length > MaxLauncherLogTailBytes)
                {
                    stream.Seek(-MaxLauncherLogTailBytes, SeekOrigin.End);
                    sought = true;
                }

                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    if (sought)
                    {
                        reader.ReadLine();
                    }

                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (lines.Count == RecentLogLineCount)
                        {
                            lines.Dequeue();
                        }

                        lines.Enqueue(line);
                    }
                }
            }

            return string.Join(Environment.NewLine, lines.ToArray());
        }

        private CacheCleanupResult CleanCache()
        {
            var result = new CacheCleanupResult();
            DeleteCacheDirectory(Path.Combine(DataDirectory, "cache"), result);
            DeleteCacheDirectory(Path.Combine(DataDirectory, "temp"), result);
            DeleteTemporaryFiles(result);
            return result;
        }

        private static void DeleteCacheDirectory(string path, CacheCleanupResult result)
        {
            if (!Directory.Exists(path))
            {
                return;
            }

            try
            {
                foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                {
                    TryDeleteFile(file, result);
                }

                Directory.Delete(path, true);
                result.DeletedDirectoryCount++;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                result.Failures.Add(path + ": " + ex.Message);
            }
        }

        private void DeleteTemporaryFiles(CacheCleanupResult result)
        {
            if (!Directory.Exists(DataDirectory))
            {
                return;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(DataDirectory, "*", SearchOption.AllDirectories);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                result.Failures.Add(DataDirectory + ": " + ex.Message);
                return;
            }

            foreach (string file in files)
            {
                string extension = Path.GetExtension(file);
                if ((string.Equals(extension, ".tmp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(extension, ".mltmp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(extension, ".download", StringComparison.OrdinalIgnoreCase))
                    && IsTempFileSafeToDelete(file))
                {
                    TryDeleteFile(file, result);
                }
            }
        }

        private static bool IsTempFileSafeToDelete(string path)
        {
            try
            {
                DateTime lastWriteUtc = File.GetLastWriteTimeUtc(path);
                if (DateTime.UtcNow - lastWriteUtc < TempFileGracePeriod)
                {
                    return false;
                }

                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void TryDeleteFile(string path, CacheCleanupResult result)
        {
            try
            {
                long length = new FileInfo(path).Length;
                File.Delete(path);
                result.DeletedFileCount++;
                result.FreedBytes += length;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                result.Failures.Add(path + ": " + ex.Message);
            }
        }
    }
}
