using System;
using System.Diagnostics;
using System.IO;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class LaunchScriptTests : IDisposable
    {
        private readonly string _dir;

        public LaunchScriptTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-script-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void WindowsScriptCarriesTokenWarningMarker()
        {
            var launcher = new LaunchService(_dir);
            var startInfo = SampleStartInfo();

            string script = launcher.BuildScriptText(startInfo, true);

            Assert.StartsWith("@echo off", script);
            Assert.Contains(L.Launch.ScriptTokenWarning, script);
            Assert.Contains("pause", script);
        }

        [Fact]
        public void UnixScriptCarriesTokenWarningMarker()
        {
            var launcher = new LaunchService(_dir);
            var startInfo = SampleStartInfo();

            string script = launcher.BuildScriptText(startInfo, false);

            Assert.StartsWith("#!/bin/sh", script);
            Assert.Contains(L.Launch.ScriptTokenWarning, script);
            Assert.Contains("exec", script);
        }

        [Fact]
        public void ExportScriptUsesPlatformNewline()
        {
            var launcher = new LaunchService(_dir);
            var startInfo = SampleStartInfo();
            string path = Path.Combine(_dir, "launch.bat");

            launcher.ExportScript(startInfo, path, true);

            string[] lines = File.ReadAllLines(path);
            Assert.Equal("@echo off", lines[0]);
            Assert.Contains(L.Launch.ScriptTokenWarning, lines[2]);
        }

        [Fact]
        public void ExportScriptRestrictsPermissionsToOwnerOnUnix()
        {
            if (OperatingSystem.IsWindows()) return;
            var launcher = new LaunchService(_dir);
            string path = Path.Combine(_dir, "launch.sh");
            File.WriteAllText(path, "old");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

            launcher.ExportScript(SampleStartInfo(), path, false);

            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.Contains("--accessToken", File.ReadAllText(path));
        }

        [Fact]
        public void PosixScriptSingleQuotesShellMetacharacters()
        {
            var launcher = new LaunchService(_dir);
            var startInfo = SampleStartInfo();
            startInfo.FileName = "/opt/java home/java";
            startInfo.WorkingDirectory = "/tmp/game; rm -rf nope";
            startInfo.Arguments = "--username \"player name\" --token \"$(touch nope)\"";

            string script = launcher.BuildScriptText(startInfo, false);

            Assert.Contains("cd '/tmp/game; rm -rf nope'", script);
            Assert.Contains("exec '/opt/java home/java'", script);
            Assert.Contains("'$(touch nope)'", script);
            Assert.Contains("mkdir -p 'logs'", script);
            Assert.Contains("ml-script-", script);
        }

        private static ProcessStartInfo SampleStartInfo()
        {
            return new ProcessStartInfo
            {
                FileName = "C:\\Program Files\\Java\\bin\\java.exe",
                WorkingDirectory = "C:\\Games\\.minecraft",
                Arguments = "\"-Xmx1G\" -cp \"a b\" net.minecraft.client.main.Main --accessToken secret",
                UseShellExecute = false,
            };
        }
    }
}
