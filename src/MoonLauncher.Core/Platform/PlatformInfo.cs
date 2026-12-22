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
                if (!process.WaitForExit(5000))
                {
                    process.Kill();
                    process.WaitForExit();
                    throw new IOException("chmod timed out for " + path);
                }

                if (process.ExitCode != 0)
                {
                    throw new IOException("chmod failed for " + path);
                }
            }
        }

        public static void RestrictToCurrentUser(string path)
        {
            if (IsWindows || string.IsNullOrEmpty(path))
            {
                return;
            }

            string mode;
            if (Directory.Exists(path))
            {
                mode = "700";
            }
            else if (File.Exists(path))
            {
                mode = "600";
            }
            else
            {
                return;
            }

            var startInfo = new System.Diagnostics.ProcessStartInfo("/bin/chmod", mode + " " + QuotePosix(path))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using (var process = System.Diagnostics.Process.Start(startInfo))
            {
                if (!process.WaitForExit(5000))
                {
                    process.Kill();
                    process.WaitForExit();
                    throw new IOException("chmod timed out for " + path);
                }

                if (process.ExitCode != 0)
                {
                    throw new IOException("chmod failed for " + path);
                }
            }
        }

        private static string QuotePosix(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\\\"") + "\"";
        }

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

        public static void TerminateProcessTree(System.Diagnostics.Process process)
        {
            if (process == null)
            {
                return;
            }

            try
            {
                if (process.HasExited)
                {
                    return;
                }
            }
            catch (InvalidOperationException)
            {
                return;
            }

            if (IsWindows)
            {
                try
                {
                    var startInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "taskkill",
                        Arguments = "/PID " + process.Id.ToString() + " /T /F",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    };
                    bool taskkillSucceeded = false;
                    using (var killer = System.Diagnostics.Process.Start(startInfo))
                    {
                        if (killer != null && killer.WaitForExit(5000) && killer.ExitCode == 0)
                        {
                            taskkillSucceeded = true;
                        }
                    }

                    bool targetExited;
                    try
                    {
                        targetExited = process.HasExited;
                    }
                    catch (InvalidOperationException)
                    {
                        targetExited = true;
                    }

                    if (taskkillSucceeded && targetExited)
                    {
                        return;
                    }
                }
                catch (Exception)
                {
                }
            }

            try
            {
                process.Kill();
                process.WaitForExit(3000);
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }
    }
}
