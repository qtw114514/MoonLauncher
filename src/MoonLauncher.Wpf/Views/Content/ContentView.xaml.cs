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

        // AGENTS 5.2 例外：滚动位置是纯视觉状态；接近底部时通知 VM 加载下一页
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
