using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Wpf.Services
{
    public sealed class ClipboardService : IClipboardService
    {
        private const int MaxClipboardAttempts = 5;
        private const int RetryDelayMilliseconds = 20;

        public void SetText(string text)
        {
            string value = text ?? string.Empty;
            for (int attempt = 0; attempt < MaxClipboardAttempts; attempt++)
            {
                try
                {
                    Clipboard.SetText(value);
                    return;
                }
                catch (ExternalException ex)
                {
                    if (attempt == MaxClipboardAttempts - 1)
                    {
                        Log.Warn("clipboard set failed: " + ex.Message);
                        return;
                    }

                    Thread.Sleep(RetryDelayMilliseconds);
                }
            }
        }
    }
}
