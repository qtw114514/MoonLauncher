using System;
using System.IO;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Platform
{
    public class AppPathsTests
    {
        [Fact]
        public void GameDirSitsBesideProgramDirectory()
        {
            Assert.Equal(
                Path.Combine(AppPaths.BaseDir, ".minecraft"),
                AppPaths.GameDir);
        }

        [Fact]
        public void ConfigDirNameFollowsPlatformConvention()
        {
            string name = PlatformInfo.IsWindows ? "MoonLauncher" : "MoonLauncher-data";

            Assert.Equal(Path.Combine(AppPaths.BaseDir, name), AppPaths.ConfigDir);
        }

        [Fact]
        public void GameFoldersAreUnderGameDir()
        {
            foreach (string dir in new[]
            {
                AppPaths.VersionsDir,
                AppPaths.LibrariesDir,
                AppPaths.AssetsDir,
                AppPaths.ModsDir,
            })
            {
                Assert.True(
                    dir.StartsWith(AppPaths.GameDir + Path.DirectorySeparatorChar, PlatformInfo.PathComparison),
                    dir + " should be under " + AppPaths.GameDir);
            }
        }

        [Fact]
        public void LogFileSitsUnderConfigLogs()
        {
            Assert.Equal(
                Path.Combine(AppPaths.ConfigDir, "logs", "launcher.log"),
                AppPaths.LogFile);
        }

        [Fact]
        public void EnsureDirectoriesCreatesStandardLayout()
        {
            bool gameExisted = Directory.Exists(AppPaths.GameDir);
            bool configExisted = Directory.Exists(AppPaths.ConfigDir);

            try
            {
                AppPaths.EnsureDirectories();

                Assert.True(Directory.Exists(AppPaths.VersionsDir));
                Assert.True(Directory.Exists(AppPaths.LibrariesDir));
                Assert.True(Directory.Exists(AppPaths.AssetsDir));
                Assert.True(Directory.Exists(AppPaths.ModsDir));
                Assert.True(Directory.Exists(AppPaths.JavaDir));
                Assert.True(Directory.Exists(Path.GetDirectoryName(AppPaths.LogFile)));
            }
            finally
            {
                if (!gameExisted)
                {
                    Directory.Delete(AppPaths.GameDir, true);
                }

                if (!configExisted)
                {
                    Directory.Delete(AppPaths.ConfigDir, true);
                }
            }
        }
    }
}
