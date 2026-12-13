using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MoonLauncher.Avalonia.Views
{
    public partial class VersionSettingsView : UserControl
    {
        public VersionSettingsView()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }
    }
}
