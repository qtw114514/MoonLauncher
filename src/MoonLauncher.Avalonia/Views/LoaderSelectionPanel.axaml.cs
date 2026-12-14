using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MoonLauncher.Avalonia.Views
{
    public partial class LoaderSelectionPanel : UserControl
    {
        public LoaderSelectionPanel()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }
    }
}
