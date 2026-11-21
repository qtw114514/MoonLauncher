using System;
using System.Diagnostics;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class ShellService : IShellService
    {
        public void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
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
