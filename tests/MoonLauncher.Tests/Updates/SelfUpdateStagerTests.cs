using System;
using System.IO;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class SelfUpdateStagerTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-stage-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void PrepareCopiesBackupWithoutChangingRunningExecutable()
        {
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app.exe");
            string downloaded = Path.Combine(_directory, "downloaded.exe");
            File.WriteAllText(current, "old");
            File.WriteAllText(downloaded, "new");

            SelfUpdatePlan plan = new SelfUpdateStager().Prepare(downloaded, current, "exe", 123, new[] { "--safe mode" }, Path.Combine(_directory, "stage"));

            Assert.Equal("old", File.ReadAllText(current));
            Assert.Equal("old", File.ReadAllText(Path.Combine(plan.StagingDirectory, "previous.exe")));
            Assert.Equal("new", File.ReadAllText(Path.Combine(plan.StagingDirectory, "update.exe")));
            Assert.Contains("apply", plan.Arguments);
        }

        [Fact]
        public void FailedSwapRestoresBackup()
        {
            Directory.CreateDirectory(_directory);
            string target = Path.Combine(_directory, "app.exe");
            string backup = Path.Combine(_directory, "backup.exe");
            string invalidUpdate = Path.Combine(_directory, "not-a-file");
            File.WriteAllText(target, "old");
            File.WriteAllText(backup, "old");
            Directory.CreateDirectory(invalidUpdate);
            File.WriteAllText(target, "partial");

            Assert.Throws<UnauthorizedAccessException>(() => SelfUpdateStager.SwapWithRollback(invalidUpdate, target, backup));

            Assert.Equal("old", File.ReadAllText(target));
        }

        [Fact]
        public void SuccessfulSwapReplacesTarget()
        {
            Directory.CreateDirectory(_directory);
            string target = Path.Combine(_directory, "app.exe");
            string update = Path.Combine(_directory, "update.exe");
            string backup = Path.Combine(_directory, "backup.exe");
            File.WriteAllText(target, "old");
            File.WriteAllText(update, "new");
            File.WriteAllText(backup, "old");

            SelfUpdateStager.SwapWithRollback(update, target, backup);

            Assert.Equal("new", File.ReadAllText(target));
        }

        [Fact]
        public void WindowsHelperReturnsFailureAndRestoresInvalidReplacement()
        {
            if (!MoonLauncher.Core.Platform.PlatformInfo.IsWindows) return;
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app.exe");
            string downloaded = Path.Combine(_directory, "downloaded.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), current);
            File.WriteAllText(downloaded, "new");
            var stager = new SelfUpdateStager();
            SelfUpdatePlan plan = stager.Prepare(downloaded, current, "exe", 999999, new[] { "/c", "exit", "0" }, Path.Combine(_directory, "stage"));
            File.Delete(Path.Combine(plan.StagingDirectory, "update.exe"));

            using (System.Diagnostics.Process process = stager.Launch(plan))
            {
                Assert.True(process.WaitForExit(15000));
                Assert.NotEqual(0, process.ExitCode);
            }

            Assert.Equal(File.ReadAllBytes(Path.Combine(plan.StagingDirectory, "previous.exe")), File.ReadAllBytes(current));
        }

        [Fact]
        public void WindowsHelperWaitsForUnconfirmedProcessAndRestoresBackup()
        {
            if (!MoonLauncher.Core.Platform.PlatformInfo.IsWindows) return;
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app.exe");
            string downloaded = Path.Combine(_directory, "downloaded.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), current);
            File.Copy(current, downloaded);
            var stager = new SelfUpdateStager { StartupConfirmSeconds = 1 };
            SelfUpdatePlan plan = stager.Prepare(
                downloaded,
                current,
                "exe",
                999999,
                new[] { "/c", "if defined " + UpdateCleanup.ReadyFileEnvVar + " (ping 127.0.0.1 -n 30) else (exit 0)" },
                Path.Combine(_directory, "stage"));

            using (System.Diagnostics.Process process = stager.Launch(plan))
            {
                Assert.True(process.WaitForExit(15000));
                Assert.Equal(1, process.ExitCode);
            }

            Assert.Equal(File.ReadAllBytes(Path.Combine(plan.StagingDirectory, "previous.exe")), File.ReadAllBytes(current));
        }

        [Fact]
        public void ArchivesCannotBeMistakenForExecutable()
        {
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "b.exe");
            string package = Path.Combine(_directory, "a.zip");
            File.WriteAllText(current, "old");
            using (var archive = System.IO.Compression.ZipFile.Open(package, System.IO.Compression.ZipArchiveMode.Create))
            {
                archive.CreateEntry("readme.txt");
            }

            Assert.Throws<System.IO.InvalidDataException>(() => new SelfUpdateStager().Prepare(package, current, "zip", 1, null));
        }

        [Fact]
        public void UnixHelperRollsBackWhenNewExecutableCrashesWithoutHandshake()
        {
            if (MoonLauncher.Core.Platform.PlatformInfo.IsWindows) return;
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app");
            string downloaded = Path.Combine(_directory, "downloaded");
            string marker = Path.Combine(_directory, "restored.txt");
            File.WriteAllText(current, "#!/bin/sh\necho restored > '" + marker + "'\n");
            File.WriteAllText(downloaded, "#!/bin/sh\nexit 1\n");
            MakeExecutable(current);
            MakeExecutable(downloaded);

            var stager = new SelfUpdateStager { StartupConfirmSeconds = 2 };
            SelfUpdatePlan plan = stager.Prepare(downloaded, current, "exe", 999999, null, Path.Combine(_directory, "stage"));
            using (System.Diagnostics.Process process = stager.Launch(plan))
            {
                Assert.True(process.WaitForExit(15000));
                Assert.Equal(1, process.ExitCode);
            }

            for (int i = 0; i < 20 && !File.Exists(marker); i++)
            {
                System.Threading.Thread.Sleep(50);
            }

            Assert.True(File.Exists(marker));
            Assert.Contains("echo restored", File.ReadAllText(current));
            Assert.True(Directory.Exists(plan.StagingDirectory));
        }

        [Fact]
        public void UnixHelperCommitsAndCleansUpWhenNewExecutableConfirmsStartup()
        {
            if (MoonLauncher.Core.Platform.PlatformInfo.IsWindows) return;
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app");
            string downloaded = Path.Combine(_directory, "downloaded");
            File.WriteAllText(current, "#!/bin/sh\nexit 0\n");
            File.WriteAllText(downloaded, "#!/bin/sh\necho ok > \"$" + UpdateCleanup.ReadyFileEnvVar + "\"\n");
            MakeExecutable(current);
            MakeExecutable(downloaded);

            var stager = new SelfUpdateStager { StartupConfirmSeconds = 3 };
            SelfUpdatePlan plan = stager.Prepare(downloaded, current, "exe", 999999, null, Path.Combine(_directory, "stage"));
            using (System.Diagnostics.Process process = stager.Launch(plan))
            {
                Assert.True(process.WaitForExit(15000));
                Assert.Equal(0, process.ExitCode);
            }

            Assert.Contains(UpdateCleanup.ReadyFileEnvVar, File.ReadAllText(current));
            Assert.False(Directory.Exists(plan.StagingDirectory));
            Assert.False(File.Exists(downloaded));
        }

        [Fact]
        public void ConfirmStartupWritesMarkerAndSweepProtectsActiveStaging()
        {
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app");
            string data = Path.Combine(_directory, "data");
            string activeStage = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "active");
            string staleStage = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "stale");
            string readyFile = Path.Combine(activeStage, UpdateCleanup.ReadyMarkerFileName);
            Directory.CreateDirectory(activeStage);
            Directory.CreateDirectory(staleStage);
            File.WriteAllText(current, "bin");

            string previous = Environment.GetEnvironmentVariable(UpdateCleanup.ReadyFileEnvVar);
            try
            {
                Environment.SetEnvironmentVariable(UpdateCleanup.ReadyFileEnvVar, readyFile);
                UpdateCleanup.ConfirmStartup();
                Assert.True(File.Exists(readyFile));
                UpdateCleanup.Sweep(current, data);
                Assert.True(Directory.Exists(activeStage));
                Assert.False(Directory.Exists(staleStage));
            }
            finally
            {
                Environment.SetEnvironmentVariable(UpdateCleanup.ReadyFileEnvVar, previous);
            }
        }

        private static void MakeExecutable(string path)
        {
            using (System.Diagnostics.Process process = System.Diagnostics.Process.Start("/bin/chmod", "+x \"" + path + "\""))
            {
                process.WaitForExit();
            }
        }

        public void Dispose()
        {
            for (int attempt = 0; attempt < 20 && Directory.Exists(_directory); attempt++)
            {
                try
                {
                    Directory.Delete(_directory, true);
                }
                catch (IOException) when (attempt < 19)
                {
                    System.Threading.Thread.Sleep(100);
                }
                catch (UnauthorizedAccessException) when (attempt < 19)
                {
                    System.Threading.Thread.Sleep(100);
                }
            }
        }
    }
}
