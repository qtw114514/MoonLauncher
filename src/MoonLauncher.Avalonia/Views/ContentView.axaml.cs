using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MoonLauncher.Avalonia.Views
{
    public partial class ContentView : UserControl
    {
        public ContentView()
        {
            AvaloniaXamlLoader.Load(this);
        }
    }
}
