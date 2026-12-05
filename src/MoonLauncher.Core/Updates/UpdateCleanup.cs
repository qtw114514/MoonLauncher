using System;
using System.IO;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public static class UpdateCleanup
    {
        public const string StagingPrefix = ".moonlauncher-update-";
        public const string ReadyFileEnvVar = "MOONLAUNCHER_UPDATE_READY_FILE";
        public const string ReadyMarkerFileName = ".moonlauncher-update-ready";
        public const int DefaultStartupConfirmSeconds = 30;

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
            }
            catch
            {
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

                try
                {
                    Directory.Delete(staging[i], true);
                }
                catch
                {
                }
            }
        }
    }
}
