using System;
using System.Runtime.InteropServices;

namespace MoonLauncher.Tui.Services
{
    internal static class ConsoleAttachment
    {
        private const uint AttachParentProcess = 0xFFFFFFFF;

        public static void EnsureAttached()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            try
            {
                if (GetConsoleWindow() == IntPtr.Zero)
                {
                    if (!AttachConsole(AttachParentProcess))
                    {
                        AllocConsole();
                    }
                }
            }
            catch
            {
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AllocConsole();
    }
}
