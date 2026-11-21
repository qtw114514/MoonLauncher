using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace MoonLauncher.Core.Platform
{
    // 物理内存估算：Windows GlobalMemoryStatusEx、macOS sysctl、Linux /proc/meminfo
    public static class MemoryInfo
    {
        public static long TotalPhysicalBytes
        {
            get
            {
                try
                {
                    if (PlatformInfo.IsWindows)
                    {
                        var status = new MemoryStatusEx();
                        status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
                        if (GlobalMemoryStatusEx(status))
                        {
                            return (long)status.TotalPhys;
                        }

                        return 0;
                    }

                    if (PlatformInfo.IsMac)
                    {
                        ulong value;
                        IntPtr size = (IntPtr)sizeof(ulong);
                        if (sysctlbyname_ulong("hw.memsize", out value, ref size, IntPtr.Zero, IntPtr.Zero) == 0)
                        {
                            return (long)value;
                        }

                        return 0;
                    }

                    return ReadLinuxMemory("MemTotal");
                }
                catch (Exception)
                {
                    return 0;
                }
            }
        }

        public static long AvailablePhysicalBytes
        {
            get
            {
                try
                {
                    if (PlatformInfo.IsWindows)
                    {
                        var status = new MemoryStatusEx();
                        status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
                        if (GlobalMemoryStatusEx(status))
                        {
                            return (long)status.AvailPhys;
                        }

                        return 0;
                    }

                    if (PlatformInfo.IsMac)
                    {
                        int pages;
                        IntPtr size = (IntPtr)sizeof(int);
                        if (sysctlbyname_int("vm.page_free_count", out pages, ref size, IntPtr.Zero, IntPtr.Zero) == 0)
                        {
                            return (long)pages * 4096L;
                        }

                        return 0;
                    }

                    return ReadLinuxMemory("MemAvailable");
                }
                catch (Exception)
                {
                    return 0;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private sealed class MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatusEx buffer);

        [DllImport("libSystem.dylib", EntryPoint = "sysctlbyname")]
        private static extern int sysctlbyname_ulong(string name, out ulong value, ref IntPtr size, IntPtr newValue, IntPtr newSize);

        [DllImport("libSystem.dylib", EntryPoint = "sysctlbyname")]
        private static extern int sysctlbyname_int(string name, out int value, ref IntPtr size, IntPtr newValue, IntPtr newSize);

        private static long ReadLinuxMemory(string key)
        {
            if (!File.Exists("/proc/meminfo"))
            {
                return 0;
            }

            string[] lines = File.ReadAllLines("/proc/meminfo");
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!line.StartsWith(key + ":", StringComparison.Ordinal))
                {
                    continue;
                }

                string rest = line.Substring(key.Length + 1).Trim();
                int space = rest.IndexOf(' ');
                string number = space > 0 ? rest.Substring(0, space) : rest;
                long kilobytes;
                if (long.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out kilobytes))
                {
                    return kilobytes * 1024L;
                }
            }

            return 0;
        }
    }
}
