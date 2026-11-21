using Avalonia.Controls;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class ClipboardService : IClipboardService
    {
        public void SetText(string text)
        {
            TopLevel top = App.MainWindow;
            if (top == null || top.Clipboard == null)
            {
                return;
            }

            _ = top.Clipboard.SetTextAsync(text ?? string.Empty);
        }
    }
}
