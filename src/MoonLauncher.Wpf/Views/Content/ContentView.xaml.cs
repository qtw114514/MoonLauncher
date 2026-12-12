using System.Windows.Controls;
using MoonLauncher.ViewModels.Content;

namespace MoonLauncher.Wpf.Views.Content
{
    public partial class ContentView : UserControl
    {
        private const double NearBottomThreshold = 100;

        public ContentView()
        {
            InitializeComponent();
            ResultsScrollViewer.ScrollChanged += OnResultsScrollChanged;
        }

        private void OnResultsScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            var viewModel = DataContext as ContentViewModel;
            if (viewModel == null)
            {
                return;
            }

            if (ResultsScrollViewer.VerticalOffset + ResultsScrollViewer.ViewportHeight
                >= ResultsScrollViewer.ExtentHeight - NearBottomThreshold)
            {
                viewModel.RequestMoreCommand.Execute(null);
            }
        }
    }
}
