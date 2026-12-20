using System;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    public static class JavaRuntime
    {
        private const int MaxEntries = 50000;
        private const long MaxEntryBytes = 512L * 1024 * 1024;
        private const long MaxTotalBytes = 4L * 1024 * 1024 * 1024;
        private const double MaxCompressionRatio = 200;
        // all.json 里的平台键；Mojang 不提供 linux-x86 之外的 32 位 Linux 运行时
        public static string PlatformKey()
        {
            if (PlatformInfo.IsWindows)
            {
                if (PlatformInfo.Arch == "arm64")
                {
                    return "windows-arm64";
                }

                return PlatformInfo.Is64Bit ? "windows-x64" : "windows-x86";
            }

            if (PlatformInfo.IsMac)
            {
                return PlatformInfo.Arch == "arm64" ? "mac-os-arm64" : "mac-os";
            }

            if (PlatformInfo.Arch == "arm64")
            {
                return "linux-arm64";
            }

            return PlatformInfo.Is64Bit ? "linux" : "linux-i386";
        }

        // 返回 bin 里的可执行文件；Windows 优先 javaw.exe
        public static string FindExecutable(string runtimeDir)
        {
            if (string.IsNullOrEmpty(runtimeDir) || !Directory.Exists(runtimeDir))
            {
                return null;
            }

            string windowed = PlatformInfo.IsWindows ? "javaw.exe" : null;
            string console = PlatformInfo.IsWindows ? "java.exe" : "java";
            return FindRecursive(runtimeDir, windowed, 0) ?? FindRecursive(runtimeDir, console, 0);
        }

        private static string FindRecursive(string directory, string exeName, int depth)
        {
            if (exeName == null || depth > 8)
            {
                return null;
            }

            string hit = FindIn(directory, exeName);
            if (hit != null)
            {
                return hit;
            }

            string[] children;
            try
            {
                children = Directory.GetDirectories(directory);
            }
            catch (Exception)
            {
                return null;
            }

            for (int i = 0; i < children.Length; i++)
            {
                hit = FindRecursive(children[i], exeName, depth + 1);
                if (hit != null)
                {
                    return hit;
                }
            }

            return null;
        }

        // 解压到 targetDir，返回定位到的 java 可执行文件；zip 结构非法时抛 InvalidDataException
        public static string ExtractZip(byte[] zipBytes, string targetDir)
        {
            using (var stream = new MemoryStream(zipBytes))
            {
                return ExtractZip(stream, targetDir);
            }
        }

        public static string ExtractZip(Stream zipStream, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            string root = Path.GetFullPath(targetDir);
            using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Read, true))
            {
                ZipSafety.ValidateArchive(zip, MaxEntries, MaxEntryBytes, MaxTotalBytes, MaxCompressionRatio);
                long totalBytes = 0;
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        continue;
                    }

                    string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string target = Path.GetFullPath(Path.Combine(targetDir, relative));
                    if (!target.StartsWith(root + Path.DirectorySeparatorChar, PlatformInfo.PathComparison))
                    {
                        continue;
                    }

                    ZipSafety.ExtractToFileBounded(entry, target, MaxEntryBytes, ref totalBytes, MaxTotalBytes);
                }
            }

            return FindExecutable(targetDir);
        }

        // "1.8.0_402" 对应 8；"17.0.8" 对应 17；"21-ea" 对应 21
        public static int ParseMajor(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                return 0;
            }

            string text = version.Trim();
            if (text.StartsWith("1.", StringComparison.Ordinal) && text.Length > 2)
            {
                text = text.Substring(2);
            }

            int major = 0;
            int i = 0;
            while (i < text.Length && char.IsDigit(text[i]) && i < 4)
            {
                major = major * 10 + (text[i] - '0');
                i++;
            }

            return major;
        }

        private static string FindIn(string home, string exeName)
        {
            if (exeName == null)
            {
                return null;
            }

            string path = Path.Combine(home, "bin", exeName);
            return File.Exists(path) ? path : null;
        }
    }
}
