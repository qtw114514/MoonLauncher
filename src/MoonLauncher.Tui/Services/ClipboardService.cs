using MoonLauncher.Abstractions.Ui;
using Terminal.Gui;

namespace MoonLauncher.Tui.Services
{
    public sealed class ClipboardService : IClipboardService
    {
        public void SetText(string text)
        {
            try
            {
                Clipboard.TrySetClipboardData(text ?? string.Empty);
            }
            catch
            {
            }
        }
    }
}
