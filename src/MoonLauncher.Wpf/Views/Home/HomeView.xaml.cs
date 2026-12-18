using System.Windows.Controls;

namespace MoonLauncher.Wpf.Views.Home
{
    public partial class HomeView : UserControl
    {
        private const double AutoScrollBottomThreshold = 24.0;

        public HomeView()
        {
            InitializeComponent();
        }

        private void OnGameLogTextChanged(object sender, TextChangedEventArgs args)
        {
            if (GameLogBox.SelectionLength > 0)
            {
                return;
            }

            bool nearBottom = GameLogBox.ExtentHeight <= GameLogBox.ViewportHeight
                || GameLogBox.VerticalOffset + GameLogBox.ViewportHeight >= GameLogBox.ExtentHeight - AutoScrollBottomThreshold;
            if (!nearBottom)
            {
                return;
            }

            GameLogBox.ScrollToEnd();
        }
    }
}
