using System.Windows;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Wpf.Services
{
    public sealed class ClipboardService : IClipboardService
    {
        public void SetText(string text)
        {
            Clipboard.SetText(text ?? string.Empty);
        }
    }
}
