using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class ShellService : IShellService
    {
        public void OpenUrl(string url)
        {
            if (!IsAllowedOpenUrl(url))
            {
                MoonLauncher.Core.Logging.Log.Warn("blocked url open with disallowed scheme");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch (Exception)
            {
            }
        }

        public static bool IsAllowedOpenUrl(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri)
                && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
        }

        public void OpenFolder(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                if (PlatformInfo.IsMac)
                {
                    Process.Start(new ProcessStartInfo { FileName = "open", Arguments = Quote(path), UseShellExecute = false });
                }
                else if (PlatformInfo.IsWindows)
                {
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = Quote(path), UseShellExecute = false });
                }
                else
                {
                    Process.Start(new ProcessStartInfo { FileName = "xdg-open", Arguments = Quote(path), UseShellExecute = false });
                }
            }
            catch (Exception)
            {
            }
        }

        public Task<bool> RegisterProtocolAsync(string scheme)
        {
            return Task.FromResult(false);
        }

        public bool TryMoveToRecycle(string path)
        {
            if (!PlatformInfo.IsWindows || string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return false;
            }

            try
            {
                string doubleNullTerminated = Path.GetFullPath(path) + "\0\0";
                const uint foDelete = 0x0003;
                const ushort fofSilent = 0x0004;
                const ushort fofNoConfirmation = 0x0010;
                const ushort fofAllowUndo = 0x0040;
                const ushort fofNoErrorUi = 0x0400;
                ushort flags = fofSilent | fofNoConfirmation | fofAllowUndo | fofNoErrorUi;

                if (IntPtr.Size == 8)
                {
                    var op64 = new ShFileOpStruct64
                    {
                        wFunc = foDelete,
                        pFrom = doubleNullTerminated,
                        fFlags = flags,
                    };
                    return SHFileOperation64(ref op64) == 0 && !op64.fAnyOperationsAborted;
                }

                var op32 = new ShFileOpStruct32
                {
                    wFunc = foDelete,
                    pFrom = doubleNullTerminated,
                    fFlags = flags,
                };
                return SHFileOperation32(ref op32) == 0 && !op32.fAnyOperationsAborted;
            }
            catch (Exception)
            {
                return false;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ShFileOpStruct64
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        private struct ShFileOpStruct32
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation64(ref ShFileOpStruct64 fileOp);

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation32(ref ShFileOpStruct32 fileOp);

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
