using System;
using System.Diagnostics;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class M3RuntimeRegressionTests
    {
        [Fact]
        public void TerminateProcessTreeKillsLongRunningChildProcess()
        {
            Process process = StartProcess(
                PlatformInfo.IsWindows ? "cmd.exe" : "sh",
                PlatformInfo.IsWindows ? "/c ping -n 30 127.0.0.1" : "-c \"sleep 30\"");
            try
            {
                Assert.False(process.HasExited);
                PlatformInfo.TerminateProcessTree(process);
                Assert.True(process.WaitForExit(5000));
                Assert.True(process.HasExited);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(3000);
                }

                process.Dispose();
            }
        }

        [Fact]
        public void TerminateProcessTreeIsSafeForExitedOrNullProcess()
        {
            PlatformInfo.TerminateProcessTree(null);
            Process process = StartProcess(
                PlatformInfo.IsWindows ? "cmd.exe" : "sh",
                PlatformInfo.IsWindows ? "/c exit 0" : "-c \"exit 0\"");
            using (process)
            {
                Assert.True(process.WaitForExit(5000));
                PlatformInfo.TerminateProcessTree(process);
                Assert.True(process.HasExited);
            }
        }

        [Fact]
        public void LanScannerSocketTimeoutsFitWithinExpiryWindow()
        {
            Assert.Equal(100, MinecraftLanScanner.ReceiveTimeoutMilliseconds);
            Assert.InRange(MinecraftLanScanner.SocketRetryMilliseconds, 1000, 2000);
        }

        private static Process StartProcess(string fileName, string arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            Process process = Process.Start(startInfo);
            Assert.NotNull(process);
            return process;
        }
    }
}
