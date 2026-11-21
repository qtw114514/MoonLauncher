using System;
using System.IO;

namespace MoonLauncher.Core.Platform
{
    // 数据目录约定见任务一第 9 条：游戏文件固定放程序旁的 .minecraft
    public static class AppPaths
    {
        public static string BaseDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        public static string GameDir
        {
            get { return Path.Combine(BaseDir, ".minecraft"); }
        }

        // Windows 用 MoonLauncher 目录；macOS / Linux 用 MoonLauncher-data
        public static string ConfigDir
        {
            get
            {
                string name = PlatformInfo.IsWindows ? "MoonLauncher" : "MoonLauncher-data";
                return Path.Combine(BaseDir, name);
            }
        }

        public static string VersionsDir
        {
            get { return Path.Combine(GameDir, "versions"); }
        }

        public static string LibrariesDir
        {
            get { return Path.Combine(GameDir, "libraries"); }
        }

        public static string AssetsDir
        {
            get { return Path.Combine(GameDir, "assets"); }
        }

        // Java 运行时放配置目录
        public static string JavaDir
        {
            get { return Path.Combine(ConfigDir, "java"); }
        }

        public static string ModsDir
        {
            get { return Path.Combine(GameDir, "mods"); }
        }

        public static string LogFile
        {
            get { return Path.Combine(ConfigDir, "logs", "launcher.log"); }
        }

        public static void EnsureDirectories()
        {
            Directory.CreateDirectory(GameDir);
            Directory.CreateDirectory(VersionsDir);
            Directory.CreateDirectory(LibrariesDir);
            Directory.CreateDirectory(AssetsDir);
            Directory.CreateDirectory(JavaDir);
            Directory.CreateDirectory(ModsDir);
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
        }
    }
}
