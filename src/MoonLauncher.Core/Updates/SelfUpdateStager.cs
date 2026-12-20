using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public sealed class SelfUpdatePlan
    {
        public string FileName { get; set; }
        public string Arguments { get; set; }
        public string StagingDirectory { get; set; }
        public string WorkingDirectory { get; set; }
    }

    public sealed class SelfUpdateStager
    {
        public int StartupConfirmSeconds { get; set; } = UpdateCleanup.DefaultStartupConfirmSeconds;
        public string LogPath { get; set; }
        public string RevisionsPath { get; set; }
        public string Channel { get; set; }
        public long Revision { get; set; }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments)
        {
            return Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, null, -1);
        }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments,
            string expectedSha256,
            long expectedSize)
        {
            if (package != "exe")
            {
                var directoryStager = CreateDirectoryStager();
                return directoryStager.Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, expectedSha256, expectedSize);
            }

            EnsureNotDevelopmentHost(currentExecutable);
            string staging = Path.Combine(
                Path.GetDirectoryName(Path.GetFullPath(currentExecutable)),
                UpdateCleanup.StagingPrefix + Guid.NewGuid().ToString("N"));
            return Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, staging, expectedSha256, expectedSize);
        }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments,
            string stagingDirectory)
        {
            return Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, stagingDirectory, null, -1);
        }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments,
            string stagingDirectory,
            string expectedSha256,
            long expectedSize)
        {
            if (package != "exe")
            {
                var directoryStager = CreateDirectoryStager();
                return directoryStager.Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, stagingDirectory, expectedSha256, expectedSize);
            }

            if (!File.Exists(downloadedPackage)) throw new FileNotFoundException("downloaded package not found", downloadedPackage);
            if (!File.Exists(currentExecutable)) throw new FileNotFoundException("current executable not found", currentExecutable);
            if (parentProcessId <= 0) throw new ArgumentOutOfRangeException("parentProcessId");
            EnsureNotDevelopmentHost(currentExecutable);

            string staging = Path.GetFullPath(stagingDirectory);
            if (Directory.Exists(staging) || File.Exists(staging)) throw new IOException(L.Updates.StagingExists);
            Directory.CreateDirectory(staging);
            PlatformInfo.RestrictToCurrentUser(staging);

            string updateFileName = PlatformInfo.IsWindows ? "update.exe" : "update";
            string backupFileName = PlatformInfo.IsWindows ? "previous.exe" : "previous";
            string update = Path.Combine(staging, updateFileName);
            string backup = Path.Combine(staging, backupFileName);
            string target = Path.GetFullPath(currentExecutable);
            string fullPackage = Path.GetFullPath(downloadedPackage);

            try
            {
                File.Copy(fullPackage, update);
                PlatformInfo.SetExecutable(update);
                File.Copy(target, backup);
                string token = WriteUpdateToken(staging);

                var request = new SelfUpdateRequest
                {
                    Mode = SelfUpdateApplier.ModeFile,
                    SourcePath = update,
                    TargetPath = target,
                    BackupPath = backup,
                    LaunchExecutable = target,
                    StagingDirectory = staging,
                    PackagePath = fullPackage,
                    Token = token,
                    PackageSha256 = expectedSha256,
                    PackageSize = expectedSize,
                    ParentProcessId = parentProcessId,
                    ConfirmSeconds = StartupConfirmSeconds,
                    LogPath = LogPath,
                    RevisionsPath = RevisionsPath,
                    Channel = Channel,
                    Revision = Revision,
                    ApplicationArguments = applicationArguments ?? new string[0],
                };

                return new SelfUpdatePlan
                {
                    FileName = update,
                    Arguments = SelfUpdateApplier.BuildArguments(request),
                    StagingDirectory = staging,
                    WorkingDirectory = Path.GetDirectoryName(target),
                };
            }
            catch
            {
                TryDeleteDirectory(staging);
                throw;
            }
        }

        public Process Launch(SelfUpdatePlan plan)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            string workingDirectory = !string.IsNullOrEmpty(plan.WorkingDirectory)
                ? plan.WorkingDirectory
                : Path.GetDirectoryName(Path.GetFullPath(plan.StagingDirectory));

            var start = new ProcessStartInfo
            {
                FileName = plan.FileName,
                Arguments = plan.Arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = workingDirectory,
            };
            Process process = Process.Start(start);
            if (process == null) throw new InvalidOperationException(L.Updates.HelperStartFailed);
            return process;
        }

        public static void SwapWithRollback(string update, string target, string backup)
        {
            try
            {
                File.Copy(update, target, true);
            }
            catch
            {
                if (File.Exists(backup)) File.Copy(backup, target, true);
                throw;
            }
        }

        internal static void EnsureNotDevelopmentHost(string executablePath)
        {
            string name = Path.GetFileNameWithoutExtension(executablePath);
            if (string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(L.Updates.DevHostUnsupported);
            }
        }

        internal static string WriteUpdateToken(string staging)
        {
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create())
            {
                random.GetBytes(bytes);
            }

            var builder = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                builder.Append(bytes[i].ToString("x2"));
            }

            string token = builder.ToString();
            PlatformInfo.RestrictToCurrentUser(staging);
            string tokenPath = Path.Combine(staging, SelfUpdateApplier.TokenFileName);
            using (var stream = new FileStream(tokenPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                PlatformInfo.RestrictToCurrentUser(tokenPath);
                byte[] content = Encoding.ASCII.GetBytes(token);
                stream.Write(content, 0, content.Length);
            }

            return token;
        }

        internal static string JoinArguments(string[] arguments, bool windows)
        {
            if (arguments == null) return string.Empty;
            var builder = new StringBuilder();
            for (int i = 0; i < arguments.Length; i++)
            {
                builder.Append(' ').Append(windows ? QuoteWindows(arguments[i]) : QuoteShell(arguments[i]));
            }

            return builder.ToString();
        }

        internal static string QuoteShell(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "'\"'\"'") + "'";
        }

        internal static string QuoteWindows(string value)
        {
            var builder = new StringBuilder();
            builder.Append('"');
            int backslashes = 0;
            value = value ?? string.Empty;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1).Append('"');
                }
                else
                {
                    builder.Append('\\', backslashes).Append(c);
                }

                backslashes = 0;
            }

            builder.Append('\\', backslashes * 2).Append('"');
            return builder.ToString();
        }

        private DirectoryUpdateStager CreateDirectoryStager()
        {
            return new DirectoryUpdateStager
            {
                StartupConfirmSeconds = StartupConfirmSeconds,
                LogPath = LogPath,
                RevisionsPath = RevisionsPath,
                Channel = Channel,
                Revision = Revision,
            };
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch
            {
            }
        }
    }
}
