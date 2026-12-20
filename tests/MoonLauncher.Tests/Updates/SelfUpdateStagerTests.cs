using System;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Platform;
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

            SelfUpdatePlan plan = new SelfUpdateStager().Prepare(downloaded, current, "exe", 123, new[] { "--safe mode", "--second" }, Path.Combine(_directory, "stage"));

            string updateFile = PlatformInfo.IsWindows ? "update.exe" : "update";
            string backupFile = PlatformInfo.IsWindows ? "previous.exe" : "previous";
            Assert.Equal("old", File.ReadAllText(current));
            Assert.Equal("old", File.ReadAllText(Path.Combine(plan.StagingDirectory, backupFile)));
            Assert.Equal("new", File.ReadAllText(Path.Combine(plan.StagingDirectory, updateFile)));
            Assert.Equal(Path.Combine(plan.StagingDirectory, updateFile), plan.FileName);
            Assert.Equal(_directory, plan.WorkingDirectory);
            Assert.Contains(SelfUpdateApplier.ApplyFlag, plan.Arguments);
        }

        [Fact]
        public void PrepareRejectsDotnetDevelopmentHost()
        {
            Directory.CreateDirectory(_directory);
            string host = Path.Combine(_directory, PlatformInfo.IsWindows ? "dotnet.exe" : "dotnet");
            string downloaded = Path.Combine(_directory, "downloaded.exe");
            File.WriteAllText(host, "host");
            File.WriteAllText(downloaded, "new");

            Assert.Throws<InvalidOperationException>(() =>
                new SelfUpdateStager().Prepare(downloaded, host, "exe", 123, null, Path.Combine(_directory, "stage")));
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
        public void ReplaceFileAtomicallyReplacesExistingTargetWithoutLeavingTempFiles()
        {
            Directory.CreateDirectory(_directory);
            string target = Path.Combine(_directory, "app.exe");
            string source = Path.Combine(_directory, "update.exe");
            File.WriteAllText(target, "old-version");
            File.WriteAllText(source, "new-version");

            SelfUpdateApplier.ReplaceFileAtomically(source, target);

            Assert.Equal("new-version", File.ReadAllText(target));
            string[] files = Directory.GetFiles(_directory);
            Assert.DoesNotContain(files, file => file.Contains(".ml-replace-"));
        }

        [Fact]
        public void ArchivesCannotBeMistakenForExecutable()
        {
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "b.exe");
            string package = Path.Combine(_directory, "a.zip");
            File.WriteAllText(current, "old");
            using (var archive = ZipFile.Open(package, ZipArchiveMode.Create))
            {
                archive.CreateEntry("readme.txt");
            }

            Assert.Throws<InvalidDataException>(() => new SelfUpdateStager().Prepare(package, current, "zip", 1, null));
        }

        [Fact]
        public void ApplierArgumentsRoundTripPreservesOptionsAndAppArguments()
        {
            var original = new SelfUpdateRequest
            {
                Mode = SelfUpdateApplier.ModeDirectory,
                SourcePath = "/tmp/stage/extracted/MoonLauncher.app",
                TargetPath = "/Applications/Moon Launcher.app",
                BackupPath = "/tmp/stage/previous",
                LaunchExecutable = "/Applications/Moon Launcher.app/Contents/MacOS/MoonLauncher.Avalonia",
                StagingDirectory = "/tmp/stage",
                PackagePath = "/tmp/update.zip",
                Token = new string('a', 64),
                PackageSha256 = new string('b', 64),
                PackageSize = 4096,
                ParentProcessId = 4242,
                ConfirmSeconds = 15,
                LogPath = "/tmp/logs/launcher.log",
                RevisionsPath = "/tmp/updates/revisions.json",
                Channel = "stable",
                Revision = 7,
                ApplicationArguments = new[] { "--flag", "value with spaces", "--quoted=\"a\"" },
            };

            string[] tokens = SplitCommandLine(SelfUpdateApplier.BuildArguments(original));
            SelfUpdateRequest parsed;
            Assert.True(SelfUpdateApplier.TryParse(tokens, out parsed));
            Assert.Equal(original.Mode, parsed.Mode);
            Assert.Equal(original.SourcePath, parsed.SourcePath);
            Assert.Equal(original.TargetPath, parsed.TargetPath);
            Assert.Equal(original.BackupPath, parsed.BackupPath);
            Assert.Equal(original.LaunchExecutable, parsed.LaunchExecutable);
            Assert.Equal(original.StagingDirectory, parsed.StagingDirectory);
            Assert.Equal(original.PackagePath, parsed.PackagePath);
            Assert.Equal(original.Token, parsed.Token);
            Assert.Equal(original.PackageSha256, parsed.PackageSha256);
            Assert.Equal(original.PackageSize, parsed.PackageSize);
            Assert.Equal(original.ParentProcessId, parsed.ParentProcessId);
            Assert.Equal(original.ConfirmSeconds, parsed.ConfirmSeconds);
            Assert.Equal(original.LogPath, parsed.LogPath);
            Assert.Equal(original.RevisionsPath, parsed.RevisionsPath);
            Assert.Equal(original.Channel, parsed.Channel);
            Assert.Equal(original.Revision, parsed.Revision);
            Assert.Equal(original.ApplicationArguments, parsed.ApplicationArguments);
        }

        [Fact]
        public void ApplierFileModeCommitsRevisionAndCleansUpOnStartupConfirm()
        {
            if (PlatformInfo.IsWindows) return;
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app");
            string downloaded = Path.Combine(_directory, "downloaded");
            string cwdRecord = Path.Combine(_directory, "cwd.txt");
            string staging = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "ok");
            string logPath = Path.Combine(_directory, "logs", "launcher.log");
            string revisionsPath = Path.Combine(_directory, "updates", "revisions.json");
            File.WriteAllText(current, "#!/bin/sh\nexit 0\n");
            File.WriteAllText(downloaded, "#!/bin/sh\npwd > '" + cwdRecord + "'\necho ok > \"$" + UpdateCleanup.ReadyFileEnvVar + "\"\n");
            MakeExecutable(current);
            MakeExecutable(downloaded);

            var stager = new SelfUpdateStager
            {
                StartupConfirmSeconds = 3,
                LogPath = logPath,
                RevisionsPath = revisionsPath,
                Channel = "stable",
                Revision = 9,
            };
            SelfUpdatePlan plan = stager.Prepare(downloaded, current, "exe", 999999, null, staging);
            SelfUpdateRequest request;
            Assert.True(SelfUpdateApplier.TryParse(SplitCommandLine(plan.Arguments), out request));

            int exitCode = SelfUpdateApplier.Execute(request);

            Assert.Equal(0, exitCode);
            Assert.Contains(UpdateCleanup.ReadyFileEnvVar, File.ReadAllText(current));
            Assert.False(Directory.Exists(staging));
            Assert.False(File.Exists(downloaded));
            Assert.True(File.Exists(logPath));
            Assert.Equal(9, new UpdateRevisionStore(revisionsPath).GetRevision("stable"));
            string actualCwd = File.ReadAllText(cwdRecord).Trim().TrimEnd('/');
            string expectedCwd = Path.GetFullPath(_directory).TrimEnd('/');
            Assert.True(
                string.Equals(actualCwd, expectedCwd, PlatformInfo.PathComparison)
                || string.Equals(actualCwd, "/private" + expectedCwd, PlatformInfo.PathComparison),
                "unexpected cwd: " + actualCwd);
        }

        [Fact]
        public void ApplierFileModeRollsBackAndPassesReasonWhenNewBinaryCrashes()
        {
            if (PlatformInfo.IsWindows) return;
            Directory.CreateDirectory(_directory);
            string current = Path.Combine(_directory, "app");
            string downloaded = Path.Combine(_directory, "downloaded");
            string marker = Path.Combine(_directory, "restored.txt");
            string staging = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "fail");
            string logPath = Path.Combine(_directory, "logs", "launcher.log");
            string revisionsPath = Path.Combine(_directory, "updates", "revisions.json");
            File.WriteAllText(current, "#!/bin/sh\nprintf '%s' \"$" + UpdateCleanup.RollbackReasonEnvVar + "\" > '" + marker + "'\n");
            File.WriteAllText(downloaded, "#!/bin/sh\nexit 1\n");
            MakeExecutable(current);
            MakeExecutable(downloaded);

            var stager = new SelfUpdateStager
            {
                StartupConfirmSeconds = 2,
                LogPath = logPath,
                RevisionsPath = revisionsPath,
                Channel = "stable",
                Revision = 12,
            };
            SelfUpdatePlan plan = stager.Prepare(downloaded, current, "exe", 999999, null, staging);
            SelfUpdateRequest request;
            Assert.True(SelfUpdateApplier.TryParse(SplitCommandLine(plan.Arguments), out request));

            int exitCode = SelfUpdateApplier.Execute(request);

            Assert.Equal(1, exitCode);
            for (int i = 0; i < 40 && !File.Exists(marker); i++)
            {
                System.Threading.Thread.Sleep(50);
            }

            Assert.True(File.Exists(marker));
            Assert.False(string.IsNullOrWhiteSpace(File.ReadAllText(marker)));
            Assert.Contains(UpdateCleanup.RollbackReasonEnvVar, File.ReadAllText(current));
            Assert.Equal(0, new UpdateRevisionStore(revisionsPath).GetRevision("stable"));
            Assert.True(File.Exists(logPath));
        }

        [Fact]
        public void MacAppUpdatePreservesUserDataOnSuccessAndRollback()
        {
            if (!PlatformInfo.IsMac) return;
            Directory.CreateDirectory(_directory);
            string appDir = Path.Combine(_directory, "MoonLauncher.app");
            string macOsDir = Path.Combine(appDir, "Contents", "MacOS");
            string currentBin = Path.Combine(macOsDir, "MoonLauncher.Avalonia");
            string minecraftDir = Path.Combine(macOsDir, ".minecraft", "saves");
            string dataDir = Path.Combine(macOsDir, "MoonLauncher-data");
            Directory.CreateDirectory(minecraftDir);
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(Path.Combine(minecraftDir, "world.dat"), "save-data");
            File.WriteAllText(Path.Combine(dataDir, "settings.json"), "{\"ok\":true}");
            File.WriteAllText(Path.Combine(appDir, "Contents", "Info.plist"), "old-plist");
            File.WriteAllText(currentBin, "#!/bin/sh\nexit 0\n");
            MakeExecutable(currentBin);

            string successZip = CreateMacAppZip("success.zip", "#!/bin/sh\necho ok > \"$" + UpdateCleanup.ReadyFileEnvVar + "\"\n", "new-plist");
            string stageOk = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "macok");
            var stager = new SelfUpdateStager
            {
                StartupConfirmSeconds = 3,
                LogPath = Path.Combine(dataDir, "logs", "launcher.log"),
            };
            SelfUpdatePlan okPlan = stager.Prepare(successZip, currentBin, "zip", 999999, null, stageOk);
            Assert.False(Directory.Exists(Path.Combine(stageOk, "previous", "Contents", "MacOS", ".minecraft")));
            Assert.False(Directory.Exists(Path.Combine(stageOk, "previous", "Contents", "MacOS", "MoonLauncher-data")));

            SelfUpdateRequest okRequest;
            Assert.True(SelfUpdateApplier.TryParse(SplitCommandLine(okPlan.Arguments), out okRequest));
            Assert.Equal(0, SelfUpdateApplier.Execute(okRequest));
            Assert.Equal("new-plist", File.ReadAllText(Path.Combine(appDir, "Contents", "Info.plist")));
            Assert.Equal("save-data", File.ReadAllText(Path.Combine(minecraftDir, "world.dat")));
            Assert.Equal("{\"ok\":true}", File.ReadAllText(Path.Combine(dataDir, "settings.json")));

            string failZip = CreateMacAppZip("fail.zip", "#!/bin/sh\nexit 1\n", "broken-plist");
            string stageFail = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "macfail");
            SelfUpdatePlan failPlan = stager.Prepare(failZip, currentBin, "zip", 999999, null, stageFail);
            SelfUpdateRequest failRequest;
            Assert.True(SelfUpdateApplier.TryParse(SplitCommandLine(failPlan.Arguments), out failRequest));
            Assert.Equal(1, SelfUpdateApplier.Execute(failRequest));
            Assert.Equal("new-plist", File.ReadAllText(Path.Combine(appDir, "Contents", "Info.plist")));
            Assert.Equal("save-data", File.ReadAllText(Path.Combine(minecraftDir, "world.dat")));
            Assert.Equal("{\"ok\":true}", File.ReadAllText(Path.Combine(dataDir, "settings.json")));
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

        [Fact]
        public void SweepSkipsMacStagingDirectoryContainingPreservedUserData()
        {
            if (!PlatformInfo.IsMac)
            {
                return;
            }

            Directory.CreateDirectory(_directory);
            string appDir = Path.Combine(_directory, "MoonLauncher.app");
            string currentBin = Path.Combine(appDir, "Contents", "MacOS", "MoonLauncher.Avalonia");
            Directory.CreateDirectory(Path.GetDirectoryName(currentBin));
            File.WriteAllText(currentBin, "bin");

            string dataStage = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "withdata");
            string savedData = Path.Combine(dataStage, "retired", "Contents", "MacOS", ".minecraft");
            Directory.CreateDirectory(savedData);
            File.WriteAllText(Path.Combine(savedData, "world.dat"), "important");

            string emptyStage = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "empty");
            Directory.CreateDirectory(emptyStage);

            UpdateCleanup.Sweep(currentBin, Path.Combine(_directory, "data"));

            Assert.True(Directory.Exists(dataStage));
            Assert.True(File.Exists(Path.Combine(savedData, "world.dat")));
            Assert.False(Directory.Exists(emptyStage));
        }

        private string CreateMacAppZip(string zipName, string binaryScript, string plistContent)
        {
            string zipPath = Path.Combine(_directory, zipName);
            using (var stream = File.Open(zipPath, FileMode.Create))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                ZipArchiveEntry bin = archive.CreateEntry("MoonLauncher.app/Contents/MacOS/MoonLauncher.Avalonia");
                bin.ExternalAttributes = 0x81ED << 16;
                using (var writer = new StreamWriter(bin.Open()))
                {
                    writer.Write(binaryScript);
                }

                ZipArchiveEntry plist = archive.CreateEntry("MoonLauncher.app/Contents/Info.plist");
                plist.ExternalAttributes = 0x81A4 << 16;
                using (var writer = new StreamWriter(plist.Open()))
                {
                    writer.Write(plistContent);
                }
            }

            return zipPath;
        }

        private static string[] SplitCommandLine(string commandLine)
        {
            var result = new System.Collections.Generic.List<string>();
            var current = new System.Text.StringBuilder();
            bool inQuotes = false;
            int backslashes = 0;
            for (int i = 0; i < commandLine.Length; i++)
            {
                char c = commandLine[i];
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    current.Append('\\', backslashes / 2);
                    if (backslashes % 2 == 0)
                    {
                        inQuotes = !inQuotes;
                    }
                    else
                    {
                        current.Append('"');
                    }

                    backslashes = 0;
                    continue;
                }

                if (backslashes > 0)
                {
                    current.Append('\\', backslashes);
                    backslashes = 0;
                }

                if (char.IsWhiteSpace(c) && !inQuotes)
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }

                    continue;
                }

                current.Append(c);
            }

            if (backslashes > 0)
            {
                current.Append('\\', backslashes);
            }

            if (current.Length > 0)
            {
                result.Add(current.ToString());
            }

            return result.ToArray();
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
