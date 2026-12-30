using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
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

            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(path));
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

        [Theory]
        [InlineData("\r\n")]
        [InlineData("\n")]
        [InlineData("\r")]
        public void WindowsScriptRejectsCrlfCommandInjection(string breakSequence)
        {
            var launcher = new LaunchService(_dir);
            ProcessStartInfo argsInfo = SampleStartInfo();
            argsInfo.Arguments += " --extra safe" + breakSequence + "whoami > pwn.txt";
            Assert.Throws<ArgumentException>(() => launcher.BuildScriptText(argsInfo, true));

            ProcessStartInfo fileInfo = SampleStartInfo();
            fileInfo.FileName += breakSequence + "whoami";
            Assert.Throws<ArgumentException>(() => launcher.BuildScriptText(fileInfo, true));

            ProcessStartInfo workDirInfo = SampleStartInfo();
            workDirInfo.WorkingDirectory += breakSequence + "whoami";
            Assert.Throws<ArgumentException>(() => launcher.BuildScriptText(workDirInfo, true));

            string batPath = Path.Combine(_dir, "injected.bat");
            Assert.Throws<ArgumentException>(() => launcher.ExportScript(argsInfo, batPath, true));
            Assert.False(File.Exists(batPath));
        }

        [Fact]
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        public async Task WindowsArgFileRestrictsAclAndDeletesOnExitOrStartFailure()
        {
            if (!PlatformInfo.IsWindows)
            {
                return;
            }

            const string id = "argfile-test";
            string json = "{\"id\":\"" + id + "\",\"type\":\"release\",\"mainClass\":\"MainClass\","
                + "\"javaVersion\":{\"majorVersion\":17},"
                + "\"minecraftArguments\":\"--accessToken ${auth_access_token}\",\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson(id, JNode.Parse(json));
            string versionDir = Path.Combine(_dir, "versions", id);
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, id + ".jar"), "jar");
            var launcher = new LaunchService(_dir);
            var session = new TokenSession();
            var options = new LaunchOptions { ExtraJvmArgs = "-Dpadding=" + new string('x', 35000) };

            ProcessStartInfo built = launcher.BuildStartInfo(info, session, "java.exe", options);
            Assert.StartsWith("@", built.Arguments);
            string argPath = built.Arguments.Substring(1).Trim('"');
            try
            {
                Assert.True(File.Exists(argPath));
                FileSecurity acl = new FileInfo(argPath).GetAccessControl();
                Assert.True(acl.AreAccessRulesProtected);
                SecurityIdentifier currentSid = WindowsIdentity.GetCurrent().User;
                var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
                Assert.NotEmpty(rules);
                Assert.All(rules, rule => Assert.Equal(currentSid, rule.IdentityReference));
            }
            finally
            {
                if (File.Exists(argPath))
                {
                    File.Delete(argPath);
                }
            }

            var before = new System.Collections.Generic.HashSet<string>(
                Directory.GetFiles(Path.GetTempPath(), "ml-args-*.txt"), StringComparer.OrdinalIgnoreCase);
            string systemDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string hostExecutable = Path.Combine(systemDir, "hostname.exe");
            Assert.True(File.Exists(hostExecutable));

            RunningGame running = launcher.Launch(info, session, hostExecutable, options);
            Task completed = await Task.WhenAny(running.ExitCode, Task.Delay(TimeSpan.FromSeconds(20)));
            Assert.Same(running.ExitCode, completed);
            AssertNoNewArgFiles(before);

            Assert.Throws<Win32Exception>(() => launcher.Launch(info, session, Path.Combine(_dir, "missing-java.exe"), options));
            AssertNoNewArgFiles(before);
        }

        private static void AssertNoNewArgFiles(System.Collections.Generic.HashSet<string> before)
        {
            foreach (string path in Directory.GetFiles(Path.GetTempPath(), "ml-args-*.txt"))
            {
                Assert.Contains(path, before);
            }
        }

        private sealed class TokenSession : IGameSession
        {
            public string PlayerName { get { return "Player"; } }
            public string Uuid { get { return "12345678-1234-1234-1234-1234567890ab"; } }
            public string AccessToken { get { return "argfile-secret-token"; } }
            public string UserType { get { return "msa"; } }
            public string Xuid { get { return "0"; } }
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
