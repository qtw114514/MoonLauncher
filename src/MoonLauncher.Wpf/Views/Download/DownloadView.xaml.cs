using System.Windows.Controls;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;

namespace MoonLauncher.Wpf.Views.Download
{
    public partial class DownloadView : UserControl
    {
        private const double NearBottomThreshold = 100;

        public DownloadView()
        {
            InitializeComponent();
        }

        private void OnResultsScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            var viewModel = DataContext as VersionsViewModel;
            ContentViewModel content = viewModel == null ? null : viewModel.Content;
            var scrollViewer = args.OriginalSource as ScrollViewer;
            if (content == null || scrollViewer == null)
            {
                return;
            }

            if (scrollViewer.VerticalOffset + scrollViewer.ViewportHeight
                >= scrollViewer.ExtentHeight - NearBottomThreshold)
            {
                content.RequestMoreCommand.Execute(null);
            }
        }
    }
}
