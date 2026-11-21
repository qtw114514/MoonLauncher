using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MoonLauncher.Core.Platform
{
    public static class PlatformInfo
    {
        public static readonly bool IsWindows =
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        public static readonly bool IsMac =
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        public static readonly bool IsLinux =
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

        public static readonly bool Is64Bit = Environment.Is64BitOperatingSystem;

        // Windows 路径不区分大小写，Unix 区分；路径相等判断一律用它
        public static readonly StringComparison PathComparison =
            IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        public static readonly StringComparer PathComparer =
            IsWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        public static string Arch
        {
            get
            {
                switch (RuntimeInformation.OSArchitecture)
                {
                    case Architecture.Arm64:
                        return "arm64";
                    case Architecture.X86:
                        return "x86";
                    default:
                        return "x64";
                }
            }
        }

        public static void SetExecutable(string path)
        {
            if (IsWindows || !File.Exists(path))
            {
                return;
            }

            var startInfo = new System.Diagnostics.ProcessStartInfo("/bin/chmod", "u+x " + QuotePosix(path))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using (var process = System.Diagnostics.Process.Start(startInfo))
            {
                process.WaitForExit(5000);
                if (process.HasExited && process.ExitCode != 0)
                {
                    throw new IOException("chmod failed for " + path);
                }
            }
        }

        private static string QuotePosix(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\\\"") + "\"";
        }

        // 只在 Windows 生效；\\?\ 前缀在 Unix 上会让路径失效
        public static string LongPath(string path)
        {
            if (!IsWindows || string.IsNullOrEmpty(path) || path.StartsWith(@"\\?\") || path.Length < 240)
            {
                return path;
            }

            string full = Path.GetFullPath(path);
            return full.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\\?\UNC\" + full.Substring(2)
                : @"\\?\" + full;
        }
    }
}
