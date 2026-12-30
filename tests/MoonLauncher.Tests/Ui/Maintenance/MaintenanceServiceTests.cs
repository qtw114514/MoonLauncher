using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Maintenance;
using Xunit;

namespace MoonLauncher.Tests.Ui.Maintenance
{
    public sealed class MaintenanceServiceTests : IDisposable
    {
        private const string OfficialUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
        private const string BmclapiUrl = "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json";
        private const string McimUrl = "https://mod.mcimirror.top/modrinth/v2/search?limit=1&query=sodium";

        private readonly string _dir;

        public MaintenanceServiceTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-maintenance-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task LauncherLogReturnsOnlyLast500Lines()
        {
            string logs = Path.Combine(_dir, "logs");
            Directory.CreateDirectory(logs);
            string[] lines = Enumerable.Range(0, 505).Select(i => "line-" + i).ToArray();
            File.WriteAllLines(Path.Combine(logs, "launcher.log"), lines);
            var service = CreateService(new GatedHttpClient());

            string text = await service.ReadLauncherLogAsync();

            string[] actual = text.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Assert.Equal(500, actual.Length);
            Assert.Equal("line-5", actual[0]);
            Assert.Equal("line-504", actual[actual.Length - 1]);
        }

        [Fact]
        public async Task MissingLauncherLogReturnsEmptyText()
        {
            var service = CreateService(new GatedHttpClient());

            Assert.Equal(string.Empty, await service.ReadLauncherLogAsync());
        }

        [Fact]
        public async Task LatestGameLogPicksNewestLaunchLog()
        {
            string gameDir = Path.Combine(_dir, "game");
            string logs = Path.Combine(gameDir, "logs");
            Directory.CreateDirectory(logs);
            string oldPath = Path.Combine(logs, "ml-launch-old.log");
            string newPath = Path.Combine(logs, "ml-launch-new.log");
            File.WriteAllText(oldPath, "old-launch-line");
            File.WriteAllText(newPath, "new-launch-line");
            DateTime now = DateTime.UtcNow;
            File.SetLastWriteTimeUtc(oldPath, now.AddMinutes(-2));
            File.SetLastWriteTimeUtc(newPath, now.AddMinutes(-1));
            var service = new MaintenanceService(new GatedHttpClient(), new CrashAnalyzer(), _dir, gameDir);

            string text = await service.ReadLatestGameLogAsync();

            Assert.Equal("new-launch-line", text);
        }

        [Fact]
        public async Task MissingGameLogReturnsEmptyText()
        {
            string gameDir = Path.Combine(_dir, "empty-game");
            Directory.CreateDirectory(gameDir);
            var service = new MaintenanceService(new GatedHttpClient(), new CrashAnalyzer(), _dir, gameDir);

            Assert.Equal(string.Empty, await service.ReadLatestGameLogAsync());
        }

        [Fact]
        public async Task SelectedCrashFileUsesCrashAnalyzer()
        {
            string path = Path.Combine(_dir, "crash.txt");
            File.WriteAllText(path, "Could not reserve enough space for object heap\n");
            var service = CreateService(new GatedHttpClient());

            CrashReport report = await service.AnalyzeCrashAsync(path);

            Assert.Equal(CrashCauseKind.Memory, Assert.Single(report.Causes).Kind);
        }

        [Fact]
        public async Task CleanupRemovesOnlyCachesAndTemporaryFiles()
        {
            string icon = WriteFile("cache/icons/player.png", new byte[] { 1, 2, 3 });
            string skin = WriteFile("cache/skins/player.png", new byte[] { 4, 5 });
            string temp = WriteFile("temp/download.data", new byte[] { 6, 7, 8, 9 });
            string settings = WriteFile("settings.json", new byte[] { 10 });
            string log = WriteFile("logs/launcher.log", new byte[] { 11 });
            string settingsTemp = WriteFile("settings.json.tmp", new byte[] { 12 });
            string downloadTemp = WriteFile("packages/item.download", new byte[] { 13 });
            File.SetLastWriteTimeUtc(settingsTemp, DateTime.UtcNow.AddMinutes(-20));
            File.SetLastWriteTimeUtc(downloadTemp, DateTime.UtcNow.AddMinutes(-20));
            string outside = Path.Combine(_dir + "-outside", "game.tmp");
            Directory.CreateDirectory(Path.GetDirectoryName(outside));
            File.WriteAllBytes(outside, new byte[] { 14 });
            try
            {
                var service = CreateService(new GatedHttpClient());

                CacheCleanupResult result = await service.CleanCacheAsync();

                Assert.False(File.Exists(icon));
                Assert.False(File.Exists(skin));
                Assert.False(File.Exists(temp));
                Assert.False(File.Exists(settingsTemp));
                Assert.False(File.Exists(downloadTemp));
                Assert.True(File.Exists(settings));
                Assert.True(File.Exists(log));
                Assert.True(File.Exists(outside));
                Assert.Equal(5, result.DeletedFileCount);
                Assert.Equal(11, result.FreedBytes);
                Assert.Empty(result.Failures);
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(outside), true);
            }
        }

        [Fact]
        public async Task CleanupSkipsRecentOrLockedTemporaryFiles()
        {
            string recentTmp = WriteFile("settings.json.tmp", new byte[] { 1, 2 });
            string staleTmp = WriteFile("stale.mltmp", new byte[] { 3, 4 });
            File.SetLastWriteTimeUtc(staleTmp, DateTime.UtcNow.AddMinutes(-20));
            var service = CreateService(new GatedHttpClient());

            CacheCleanupResult result = await service.CleanCacheAsync();

            Assert.True(File.Exists(recentTmp));
            Assert.False(File.Exists(staleTmp));
            Assert.Equal(1, result.DeletedFileCount);
            Assert.Empty(result.Failures);
        }

        [Fact]
        public async Task SourceTestsStartTogetherAndReturnIndividualFailures()
        {
            var http = new GatedHttpClient();
            var service = CreateService(http);

            Task<IList<SourceConnectivityResult>> pending = service.TestSourcesAsync();
            Task first = await Task.WhenAny(http.AllStarted, Task.Delay(2000));
            Assert.Same(http.AllStarted, first);
            http.Succeed(OfficialUrl);
            http.Fail(BmclapiUrl, new HttpRequestException("offline"));
            http.Succeed(McimUrl);
            IList<SourceConnectivityResult> results = await pending;

            Assert.Equal(3, results.Count);
            Assert.Equal(L.More.OfficialSourceName, results[0].SourceName);
            Assert.True(results[0].IsReachable);
            Assert.Equal("BMCLAPI", results[1].SourceName);
            Assert.False(results[1].IsReachable);
            Assert.Equal("offline", results[1].Error);
            Assert.Equal("MCIM", results[2].SourceName);
            Assert.True(results[2].IsReachable);
        }


        [Fact]
        public void CrashReportsAreListedNewestFirst()
        {
            string gameDir = Path.Combine(_dir, "game");
            string reports = Path.Combine(gameDir, "crash-reports");
            Directory.CreateDirectory(reports);
            string older = Path.Combine(reports, "crash-old.txt");
            string newer = Path.Combine(reports, "crash-new.txt");
            File.WriteAllText(older, "old");
            File.WriteAllText(newer, "new");
            File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddHours(-2));
            File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddHours(-1));
            var service = new MaintenanceService(new GatedHttpClient(), new CrashAnalyzer(), _dir, gameDir);

            IList<string> listed = service.ListCrashReports();

            Assert.Equal(2, listed.Count);
            Assert.Equal(newer, listed[0]);
            Assert.Equal(older, listed[1]);
        }

        [Fact]
        public void MissingCrashReportDirectoryReturnsEmptyList()
        {
            string gameDir = Path.Combine(_dir, "empty-game");
            Directory.CreateDirectory(gameDir);
            var service = new MaintenanceService(new GatedHttpClient(), new CrashAnalyzer(), _dir, gameDir);

            Assert.Empty(service.ListCrashReports());
        }

        private MaintenanceService CreateService(IHttpClient http)
        {
            return new MaintenanceService(http, new CrashAnalyzer(), _dir);
        }

        private string WriteFile(string relativePath, byte[] bytes)
        {
            string path = Path.Combine(_dir, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private sealed class GatedHttpClient : IHttpClient
        {
            private readonly Dictionary<string, TaskCompletionSource<string>> _responses =
                new Dictionary<string, TaskCompletionSource<string>>(StringComparer.Ordinal);
            private int _started;

            public GatedHttpClient()
            {
                NewResponse(OfficialUrl);
                NewResponse(BmclapiUrl);
                NewResponse(McimUrl);
            }

            public Task AllStarted { get { return _allStarted.Task; } }

            public void Succeed(string url)
            {
                _responses[url].SetResult("ok");
            }

            public void Fail(string url, Exception error)
            {
                _responses[url].SetException(error);
            }

            public Task<string> GetStringAsync(string url)
            {
                TaskCompletionSource<string> response = _responses[url];
                if (Interlocked.Increment(ref _started) == 3)
                {
                    _allStarted.SetResult(true);
                }

                return response.Task;
            }

            public Task<JNode> GetJsonAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
            {
                return GetStringAsync(url);
            }

            public Task<byte[]> GetBytesAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
            {
                return GetBytesAsync(url);
            }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            private TaskCompletionSource<string> NewResponse(string url)
            {
                var response = new TaskCompletionSource<string>();
                _responses.Add(url, response);
                return response;
            }

            private readonly TaskCompletionSource<bool> _allStarted = new TaskCompletionSource<bool>();
        }
    }
}
