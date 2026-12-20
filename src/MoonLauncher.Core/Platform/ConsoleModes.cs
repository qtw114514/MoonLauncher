using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MoonLauncher.Core.Platform
{
    public static class ConsoleModes
    {
        private const int EnableVirtualTerminalProcessing = 0x0004;
        private const uint Utf8CodePage = 65001;
        private const int StdOutputHandle = -11;

        public static bool TryEnableVt(out bool redirected)
        {
            redirected = false;
            if (!PlatformInfo.IsWindows)
            {
                return true;
            }

            try
            {
                if (Console.IsOutputRedirected || Console.IsInputRedirected)
                {
                    redirected = true;
                    return false;
                }

                IntPtr output = GetStdHandle(StdOutputHandle);
                int mode;
                if (output == InvalidHandleValue
                    || !GetConsoleMode(output, out mode)
                    || !SetConsoleMode(output, mode | EnableVirtualTerminalProcessing))
                {
                    return false;
                }

                SetConsoleOutputCP(Utf8CodePage);
                SetConsoleCP(Utf8CodePage);
                Console.OutputEncoding = new UTF8Encoding(false);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr handle, out int mode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(IntPtr handle, int mode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleOutputCP(uint codePage);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleCP(uint codePage);
    }
}
