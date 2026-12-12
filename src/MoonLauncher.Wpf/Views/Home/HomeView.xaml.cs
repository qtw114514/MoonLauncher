using System.Windows.Controls;

namespace MoonLauncher.Wpf.Views.Home
{
    public partial class HomeView : UserControl
    {
        public HomeView()
        {
            InitializeComponent();
        }

        private void OnGameLogTextChanged(object sender, TextChangedEventArgs args)
        {
            GameLogBox.CaretIndex = GameLogBox.Text.Length;
            GameLogBox.ScrollToEnd();
        }
    }
}
