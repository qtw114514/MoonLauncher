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
