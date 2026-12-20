using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class SelfUpdateApplierSecurityTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-update-sec-" + Guid.NewGuid().ToString("N"));

        public SelfUpdateApplierSecurityTests()
        {
            Directory.CreateDirectory(_directory);
        }

        [Fact]
        public void TryRunRejectsExternallyConstructedRequestWithoutToken()
        {
            string current = WriteFile("app.exe", "old");
            string downloaded = WriteFile("downloaded.exe", "new");
            string staging = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "manual");
            Directory.CreateDirectory(staging);
            string source = WriteFile(Path.Combine(UpdateCleanup.StagingPrefix + "manual", "update.exe"), "new");
            string backup = WriteFile(Path.Combine(UpdateCleanup.StagingPrefix + "manual", "previous.exe"), "old");

            var args = new List<string>
            {
                SelfUpdateApplier.ApplyFlag,
                "--mode", SelfUpdateApplier.ModeFile,
                "--source", source,
                "--target", current,
                "--backup", backup,
                "--launch", current,
                "--staging", staging,
                "--package", downloaded,
                "--parent-pid", "999999",
            };

            Assert.False(SelfUpdateApplier.TryParse(args.ToArray(), out _));
            int exitCode;
            Assert.True(SelfUpdateApplier.TryRun(args.ToArray(), out exitCode));
            Assert.Equal(2, exitCode);
            Assert.Equal("old", File.ReadAllText(current));
        }

        [Fact]
        public void ForgedTokenIsRejectedWithoutConsumingStagedToken()
        {
            string current = WriteFile("app.exe", "old");
            string downloaded = WriteFile("downloaded.exe", "new");
            string staging = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "forged");
            SelfUpdatePlan plan = new SelfUpdateStager().Prepare(downloaded, current, "exe", 999999, null, staging);
            Assert.True(SelfUpdateApplier.TryParse(Split(plan.Arguments), out SelfUpdateRequest forged));

            string realToken = forged.Token;
            forged.Token = new string('0', 64);
            int exitCode;
            Assert.True(SelfUpdateApplier.TryRun(Split(SelfUpdateApplier.BuildArguments(forged)), out exitCode));
            Assert.Equal(2, exitCode);
            Assert.Equal("old", File.ReadAllText(current));
            Assert.Equal(realToken, File.ReadAllText(Path.Combine(staging, SelfUpdateApplier.TokenFileName)).Trim());
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(forged));
        }

        [Fact]
        public void ConsumedOneTimeTokenCannotBeReplayed()
        {
            string current = WriteFile("app.exe", "old");
            byte[] packageBytes = Encoding.UTF8.GetBytes("new-package");
            string downloaded = Path.Combine(_directory, "downloaded.exe");
            File.WriteAllBytes(downloaded, packageBytes);
            string staging = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "replay");
            SelfUpdatePlan plan = new SelfUpdateStager().Prepare(
                downloaded, current, "exe", 999999, null, staging, Sha256Hex(packageBytes), packageBytes.Length);
            Assert.True(SelfUpdateApplier.TryParse(Split(plan.Arguments), out SelfUpdateRequest request));

            File.WriteAllText(downloaded, "tampered");
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(request));
            Assert.False(File.Exists(Path.Combine(staging, SelfUpdateApplier.TokenFileName)));
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(request));
            Assert.Equal("old", File.ReadAllText(current));
        }

        [Fact]
        public void ExecuteConsumesTokenAndRejectsSecondRunOnUnix()
        {
            if (OperatingSystem.IsWindows()) return;
            string current = WriteFile("app", "#!/bin/sh\nexit 0\n");
            string downloaded = WriteFile("downloaded", "#!/bin/sh\necho ok > \"$" + UpdateCleanup.ReadyFileEnvVar + "\"\n");
            PlatformInfo.SetExecutable(current);
            PlatformInfo.SetExecutable(downloaded);
            string staging = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "unix-replay");
            SelfUpdatePlan plan = new SelfUpdateStager().Prepare(downloaded, current, "exe", 999999, null, staging);
            Assert.True(SelfUpdateApplier.TryParse(Split(plan.Arguments), out SelfUpdateRequest request));

            Assert.Equal(0, SelfUpdateApplier.Execute(request));
            Assert.False(File.Exists(Path.Combine(staging, SelfUpdateApplier.TokenFileName)));
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(request));
        }

        [Fact]
        public void RejectsTargetStagingAndSourceOutsideInstallLayout()
        {
            string current = WriteFile("app.exe", "old");
            string downloaded = WriteFile("downloaded.exe", "new");
            string staging = Path.Combine(_directory, UpdateCleanup.StagingPrefix + "layout");
            SelfUpdatePlan plan = new SelfUpdateStager().Prepare(downloaded, current, "exe", 999999, null, staging);

            Assert.True(SelfUpdateApplier.TryParse(Split(plan.Arguments), out SelfUpdateRequest baseRequest));

            var wrongParent = Clone(baseRequest);
            string subDir = Path.Combine(_directory, "other");
            Directory.CreateDirectory(subDir);
            wrongParent.TargetPath = Path.Combine(subDir, "app.exe");
            wrongParent.LaunchExecutable = wrongParent.TargetPath;
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(wrongParent));

            var wrongLaunch = Clone(baseRequest);
            wrongLaunch.LaunchExecutable = WriteFile("other.exe", "other");
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(wrongLaunch));

            var outsideSource = Clone(baseRequest);
            outsideSource.SourcePath = downloaded;
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(outsideSource));

            string customStaging = Path.Combine(_directory, "custom-stage");
            Directory.CreateDirectory(customStaging);
            File.Copy(Path.Combine(staging, "update.exe"), Path.Combine(customStaging, "update.exe"));
            File.Copy(Path.Combine(staging, "previous.exe"), Path.Combine(customStaging, "previous.exe"));
            File.Copy(
                Path.Combine(staging, SelfUpdateApplier.TokenFileName),
                Path.Combine(customStaging, SelfUpdateApplier.TokenFileName));
            var badPrefix = Clone(baseRequest);
            badPrefix.StagingDirectory = customStaging;
            badPrefix.SourcePath = Path.Combine(customStaging, "update.exe");
            badPrefix.BackupPath = Path.Combine(customStaging, "previous.exe");
            Assert.Throws<InvalidDataException>(() => SelfUpdateApplier.Execute(badPrefix));

            Assert.Equal("old", File.ReadAllText(current));
        }

        [Fact]
        public void TokenAndStagingAreOwnerOnlyOnUnix()
        {
            if (OperatingSystem.IsWindows()) return;
            string current = WriteFile("app", "old");
            string firstPackage = WriteFile("pkg1", "one");
            string secondPackage = WriteFile("pkg2", "two");

            SelfUpdatePlan first = new SelfUpdateStager().Prepare(
                firstPackage, current, "exe", 999999, null, Path.Combine(_directory, UpdateCleanup.StagingPrefix + "perm1"));
            SelfUpdatePlan second = new SelfUpdateStager().Prepare(
                secondPackage, current, "exe", 999999, null, Path.Combine(_directory, UpdateCleanup.StagingPrefix + "perm2"));

            Assert.True(SelfUpdateApplier.TryParse(Split(first.Arguments), out SelfUpdateRequest r1));
            Assert.True(SelfUpdateApplier.TryParse(Split(second.Arguments), out SelfUpdateRequest r2));
            Assert.NotEqual(r1.Token, r2.Token);
            Assert.Equal(64, r1.Token.Length);

            UnixFileMode fileMode = File.GetUnixFileMode(Path.Combine(r1.StagingDirectory, SelfUpdateApplier.TokenFileName));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, fileMode);
            UnixFileMode dirMode = File.GetUnixFileMode(r1.StagingDirectory);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, dirMode);
        }

        private string WriteFile(string relative, string content)
        {
            string path = Path.Combine(_directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
            return path;
        }

        private static SelfUpdateRequest Clone(SelfUpdateRequest source)
        {
            SelfUpdateRequest copy;
            Assert.True(SelfUpdateApplier.TryParse(Split(SelfUpdateApplier.BuildArguments(source)), out copy));
            return copy;
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string[] Split(string commandLine)
        {
            var result = new List<string>();
            var current = new StringBuilder();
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
                    if (backslashes % 2 == 0) inQuotes = !inQuotes;
                    else current.Append('"');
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

            if (backslashes > 0) current.Append('\\', backslashes);
            if (current.Length > 0) result.Add(current.ToString());
            return result.ToArray();
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
            }
            catch
            {
            }
        }
    }
}
