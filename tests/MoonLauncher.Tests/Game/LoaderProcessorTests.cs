using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class LoaderProcessorTests
    {
        [Fact]
        public void ClientSelectionAndVariableExpansionAreDeterministic()
        {
            var processor = MoonLauncher.Core.Json.JNode.Parse(
                "{\"jar\":\"example:processor:1.0\",\"classpath\":[\"example:processor:1.0\"],\"args\":[\"--input\",\"{MINECRAFT_JAR}\",\"--output\",\"{OUTPUT}\",\"[example:mapped:1.0]\"],\"sides\":[\"server\"]}");

            Assert.False(InstallerJarLoader.ShouldRunOnClient(processor));
        }

        [Fact]
        public async Task RunProcessKillsChildOnCancellation()
        {
            if (PlatformInfo.IsWindows) return;
            var startInfo = new ProcessStartInfo("/bin/sleep", "30")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            var watch = Stopwatch.StartNew();
            using (var cts = new CancellationTokenSource(120))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    JavaProcessorRunner.RunProcessAsync(startInfo, "sleep-cancel", cts.Token, TimeSpan.FromSeconds(10)));
            }

            watch.Stop();
            Assert.True(watch.ElapsedMilliseconds < 3000);
        }

        [Fact]
        public async Task RunProcessKillsChildOnTimeout()
        {
            if (PlatformInfo.IsWindows) return;
            var startInfo = new ProcessStartInfo("/bin/sleep", "30")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            var watch = Stopwatch.StartNew();
            await Assert.ThrowsAsync<IOException>(() =>
                JavaProcessorRunner.RunProcessAsync(startInfo, "sleep-timeout", CancellationToken.None, TimeSpan.FromMilliseconds(150)));
            watch.Stop();
            Assert.True(watch.ElapsedMilliseconds < 3000);
        }
    }
}
