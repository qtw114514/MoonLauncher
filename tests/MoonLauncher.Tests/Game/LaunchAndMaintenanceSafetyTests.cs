using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Maintenance;
using MoonLauncher.Core.Worlds;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class LaunchAndMaintenanceSafetyTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-launch-safety-" + Guid.NewGuid().ToString("N"));

        public LaunchAndMaintenanceSafetyTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [Fact]
        public async Task CancelledTokenNeverStartsGameProcess()
        {
            var launcher = new LaunchService(_dir);
            VersionInfo info = CreateVersion("java8", 8);
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                await Assert.ThrowsAsync<OperationCanceledException>(() =>
                    launcher.LaunchAsync(info, new TestSession(), Path.Combine(_dir, "missing-java"), new LaunchOptions(), cts.Token));
                Assert.Throws<OperationCanceledException>(() =>
                    launcher.Launch(info, new TestSession(), Path.Combine(_dir, "missing-java"), new LaunchOptions(), cts.Token));
            }

            Assert.Empty(Directory.GetFiles(_dir, "ml-launch-*.log", SearchOption.AllDirectories));
        }

        [Fact]
        public void Java8ZgcFailsBeforeJvmStartWhileJava17IsAllowed()
        {
            var launcher = new LaunchService(_dir);
            var session = new TestSession();
            var options = new LaunchOptions { Gc = LaunchService.GcZ, ExtraJvmArgs = "-XX:+UseZGC" };
            InvalidOperationException java8Error = Assert.Throws<InvalidOperationException>(() =>
                launcher.Launch(CreateVersion("java8-zgc", 8), session, Path.Combine(_dir, "missing-java8"), options));
            Assert.Contains("UseZGC", java8Error.Message);
            Assert.Contains(L.VersionSettings.GcHintZ, java8Error.Message);

            var explicitArgLauncher = new LaunchService(_dir);
            var explicitOptions = new LaunchOptions { ExtraJvmArgs = "-XX:+UseZGC" };
            Assert.Throws<InvalidOperationException>(() =>
                explicitArgLauncher.Launch(CreateVersion("java11-zgc", 11), session, Path.Combine(_dir, "missing-java11"), explicitOptions));

            var startInfo = launcher.BuildStartInfo(CreateVersion("java17-zgc", 17), session, "java17", options);
            Assert.Contains("-XX:+UseZGC", startInfo.Arguments);
        }

        [Fact]
        public async Task IsolatedCrashReportsAreMergedAndAnalyzed()
        {
            string gameDir = Path.Combine(_dir, "game");
            string rootDir = Path.Combine(gameDir, "crash-reports");
            string isolatedDir = Path.Combine(gameDir, "versions", "isolated-1.20.1", "crash-reports");
            Directory.CreateDirectory(rootDir);
            Directory.CreateDirectory(isolatedDir);
            string rootReport = Path.Combine(rootDir, "crash-root.txt");
            string isolatedReport = Path.Combine(isolatedDir, "crash-isolated.log");
            File.WriteAllText(rootReport, "root crash");
            File.WriteAllText(isolatedReport, "java.lang.OutOfMemoryError: Java heap space");
            File.SetLastWriteTimeUtc(rootReport, DateTime.UtcNow.AddHours(-2));
            File.SetLastWriteTimeUtc(isolatedReport, DateTime.UtcNow.AddHours(-1));
            var service = new MaintenanceService(new UnusedHttpClient(), new CrashAnalyzer(), Path.Combine(_dir, "data"), gameDir);

            IList<string> reports = service.ListCrashReports();

            Assert.Equal(2, reports.Count);
            Assert.Equal(Path.GetFullPath(isolatedReport), reports[0]);
            Assert.Equal(Path.GetFullPath(rootReport), reports[1]);
            CrashReport analyzed = await service.AnalyzeCrashAsync(reports[0]);
            Assert.Equal("crash-isolated.log", analyzed.SourceLogName);
        }

        [Fact]
        public void RunningWorldBackupIsRejectedWithoutProducingZip()
        {
            string saves = Path.Combine(_dir, "saves");
            string versionDir = Path.Combine(_dir, "versions", "running");
            string world = Path.Combine(saves, "World");
            Directory.CreateDirectory(world);
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(world, "level.dat"), "data");
            var service = new WorldService();

            IOException error = Assert.Throws<IOException>(() => service.Backup(saves, versionDir, "World", () => true));

            Assert.Equal(L.Launch.AlreadyRunning, error.Message);
            Assert.False(Directory.Exists(Path.Combine(versionDir, "backups")));
        }

        private static VersionInfo CreateVersion(string id, int javaMajor)
        {
            return VersionInfo.FromJson(id, JNode.Parse("{\"id\":\"" + id + "\",\"mainClass\":\"Main\",\"javaVersion\":{\"majorVersion\":"
                + javaMajor + "},\"minecraftArguments\":\"--version ${version_name}\",\"libraries\":[]}"));
        }

        private sealed class TestSession : IGameSession
        {
            public string PlayerName { get { return "Player"; } }
            public string Uuid { get { return "12345678-1234-1234-1234-1234567890ab"; } }
            public string AccessToken { get { return "token"; } }
            public string UserType { get { return "msa"; } }
            public string Xuid { get { return "0"; } }
        }

        private sealed class UnusedHttpClient : IHttpClient
        {
            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }
    }
}
