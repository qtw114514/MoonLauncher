using System;
using System.Diagnostics;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Tui.Services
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
            return false;
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
