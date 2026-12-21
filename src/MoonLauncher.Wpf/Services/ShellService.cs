using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Wpf.Services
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
            try
            {
                if (PlatformInfo.IsWindows)
                {
                    Process.Start("explorer.exe", path);
                }
                else
                {
                    Process.Start("xdg-open", path);
                }
            }
            catch (Exception)
            {
            }
        }

        // 协议注册需要写注册表与安装器配合；未实现前统一返回未注册
        public Task<bool> RegisterProtocolAsync(string scheme)
        {
            return Task.FromResult(false);
        }

        // 回收站是 Windows Shell 能力；目录与文件都支持，失败降级 false
        public bool TryMoveToRecycle(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    return true;
                }

                FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
