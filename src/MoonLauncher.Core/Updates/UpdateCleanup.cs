using System;
using System.IO;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public static class UpdateCleanup
    {
        public const string StagingPrefix = ".moonlauncher-update-";

        // 全部 best-effort：清理失败不阻塞启动，残留留到下次启动再扫
        public static void Sweep(string currentExecutable, string dataDirectory)
        {
            try
            {
                SweepStagingDirectories(currentExecutable);
            }
            catch
            {
            }

            try
            {
                SweepDownloadedPackage(dataDirectory);
            }
            catch
            {
            }
        }

        private static void SweepStagingDirectories(string currentExecutable)
        {
            string executableDirectory = Path.GetDirectoryName(Path.GetFullPath(currentExecutable));
            DeleteStagingIn(executableDirectory);
            if (!PlatformInfo.IsMac)
            {
                return;
            }

            // mac 的暂存目录建在 .app 旁边，不在 Contents/MacOS 里
            var directory = new DirectoryInfo(executableDirectory);
            while (directory != null)
            {
                if (directory.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                {
                    DeleteStagingIn(directory.Parent == null ? null : directory.Parent.FullName);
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

        private static void DeleteStagingIn(string directory)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return;
            }

            string[] staging = Directory.GetDirectories(directory, StagingPrefix + "*");
            for (int i = 0; i < staging.Length; i++)
            {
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
