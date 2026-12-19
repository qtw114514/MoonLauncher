using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public static class UpdateCleanup
    {
        public const string StagingPrefix = ".moonlauncher-update-";
        public const string ReadyFileEnvVar = "MOONLAUNCHER_UPDATE_READY_FILE";
        public const string CleanupStagingEnvVar = "MOONLAUNCHER_UPDATE_STAGING_DIR";
        public const string CleanupPackageEnvVar = "MOONLAUNCHER_UPDATE_PACKAGE_PATH";
        public const string HelperPidEnvVar = "MOONLAUNCHER_UPDATE_HELPER_PID";
        public const string RollbackReasonEnvVar = "MOONLAUNCHER_UPDATE_ROLLBACK_REASON";
        public const string ReadyMarkerFileName = ".moonlauncher-update-ready";
        public const int DefaultStartupConfirmSeconds = 30;

        private const int HelperExitWaitMs = 10000;
        private const int CleanupRetryAttempts = 20;
        private const int CleanupRetryDelayMs = 250;

        public static void ConfirmStartup()
        {
            try
            {
                string readyPath = Environment.GetEnvironmentVariable(ReadyFileEnvVar);
                if (string.IsNullOrWhiteSpace(readyPath))
                {
                    return;
                }

                string fullPath = Path.GetFullPath(readyPath);
                string parent = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                {
                    File.WriteAllText(fullPath, "ok");
                }

                string staging = Environment.GetEnvironmentVariable(CleanupStagingEnvVar);
                string package = Environment.GetEnvironmentVariable(CleanupPackageEnvVar);
                string helperPidText = Environment.GetEnvironmentVariable(HelperPidEnvVar);
                Environment.SetEnvironmentVariable(CleanupStagingEnvVar, null);
                Environment.SetEnvironmentVariable(CleanupPackageEnvVar, null);
                Environment.SetEnvironmentVariable(HelperPidEnvVar, null);

                int helperPid;
                int.TryParse(helperPidText, NumberStyles.Integer, CultureInfo.InvariantCulture, out helperPid);
                if (!string.IsNullOrWhiteSpace(staging) || !string.IsNullOrWhiteSpace(package))
                {
                    var ignored = Task.Run(() => CleanupAfterHelperExit(helperPid, staging, package));
                }
            }
            catch
            {
            }
        }

        public static string ReadRollbackReason()
        {
            try
            {
                string reason = Environment.GetEnvironmentVariable(RollbackReasonEnvVar);
                Environment.SetEnvironmentVariable(RollbackReasonEnvVar, null);
                return string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            }
            catch
            {
                return null;
            }
        }

        public static void Sweep(string currentExecutable, string dataDirectory)
        {
            string protectedStaging = ActiveStagingDirectory();
            try
            {
                SweepStagingDirectories(currentExecutable, protectedStaging);
            }
            catch
            {
            }

            if (string.IsNullOrEmpty(protectedStaging))
            {
                try
                {
                    SweepDownloadedPackage(dataDirectory);
                }
                catch
                {
                }
            }
        }

        private static void CleanupAfterHelperExit(int helperPid, string staging, string package)
        {
            if (helperPid > 0)
            {
                try
                {
                    using (Process helper = Process.GetProcessById(helperPid))
                    {
                        helper.WaitForExit(HelperExitWaitMs);
                    }
                }
                catch
                {
                }
            }

            for (int attempt = 0; attempt < CleanupRetryAttempts; attempt++)
            {
                bool packageDone = string.IsNullOrWhiteSpace(package) || TryDeleteFile(package);
                bool stagingDone = string.IsNullOrWhiteSpace(staging) || TryDeleteDirectory(staging);
                if (packageDone && stagingDone)
                {
                    return;
                }

                Thread.Sleep(CleanupRetryDelayMs);
            }
        }

        private static bool TryDeleteFile(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return true;
                }

                File.Delete(path);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryDeleteDirectory(string path)
        {
            try
            {
                if (!Directory.Exists(path))
                {
                    return true;
                }

                Directory.Delete(path, true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ActiveStagingDirectory()
        {
            try
            {
                string readyPath = Environment.GetEnvironmentVariable(ReadyFileEnvVar);
                if (string.IsNullOrWhiteSpace(readyPath))
                {
                    return null;
                }

                return Path.GetDirectoryName(Path.GetFullPath(readyPath));
            }
            catch
            {
                return null;
            }
        }

        private static void SweepStagingDirectories(string currentExecutable, string protectedStaging)
        {
            string executableDirectory = Path.GetDirectoryName(Path.GetFullPath(currentExecutable));
            DeleteStagingIn(executableDirectory, protectedStaging);
            if (!PlatformInfo.IsMac)
            {
                return;
            }

            var directory = new DirectoryInfo(executableDirectory);
            while (directory != null)
            {
                if (directory.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                {
                    DeleteStagingIn(directory.Parent == null ? null : directory.Parent.FullName, protectedStaging);
                    return;
                }

                directory = directory.Parent;
            }
        }

        private static void SweepDownloadedPackage(string dataDirectory)
        {
            string download = Path.Combine(Path.GetFullPath(dataDirectory), "updates", "download");
            if (Directory.Exists(download))
            {
                Directory.Delete(download, true);
            }
        }

        private static readonly string[] PreservedUserDataNames = { ".minecraft", "MoonLauncher-data" };

        private static void DeleteStagingIn(string directory, string protectedStaging)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return;
            }

            string[] staging = Directory.GetDirectories(directory, StagingPrefix + "*");
            for (int i = 0; i < staging.Length; i++)
            {
                if (!string.IsNullOrEmpty(protectedStaging)
                    && string.Equals(Path.GetFullPath(staging[i]), protectedStaging, PlatformInfo.PathComparison))
                {
                    continue;
                }

                if (ContainsPreservedUserData(staging[i]))
                {
                    continue;
                }

                try
                {
                    Directory.Delete(staging[i], true);
                }
                catch
                {
                }
            }
        }

        private static bool ContainsPreservedUserData(string stagingDirectory)
        {
            if (!PlatformInfo.IsMac || !Directory.Exists(stagingDirectory))
            {
                return false;
            }

            try
            {
                string[] subdirs = Directory.GetDirectories(stagingDirectory);
                for (int i = 0; i < subdirs.Length; i++)
                {
                    string macOsDir = Path.Combine(subdirs[i], "Contents", "MacOS");
                    if (!Directory.Exists(macOsDir))
                    {
                        continue;
                    }

                    for (int j = 0; j < PreservedUserDataNames.Length; j++)
                    {
                        if (Directory.Exists(Path.Combine(macOsDir, PreservedUserDataNames[j])))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
                return true;
            }

            return false;
        }
    }
}
