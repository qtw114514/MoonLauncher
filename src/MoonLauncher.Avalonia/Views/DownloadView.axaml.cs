using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Game;

namespace MoonLauncher.Avalonia.Views
{
    public partial class DownloadView : UserControl
    {
        private const double NearBottomThreshold = 100;

        private VersionsViewModel _viewModel;
        private ScrollViewer _resultsScroll;
        private bool _resultsScrollHooked;

        public DownloadView()
        {
            AvaloniaXamlLoader.Load(this);
            DataContextChanged += OnDataContextChanged;
            LayoutUpdated += OnLayoutUpdated;
        }

        private void OnDataContextChanged(object sender, EventArgs args)
        {
            _viewModel = DataContext as VersionsViewModel;
        }

        private void OnLayoutUpdated(object sender, EventArgs args)
        {
            HookResultsScroll();
        }

        // ScrollViewer 在 ListBox 模板里，等首个布局后再挂事件
        private void HookResultsScroll()
        {
            if (_resultsScrollHooked)
            {
                return;
            }

            var list = this.FindControl<ListBox>("ResultsList");
            _resultsScroll = list == null ? null : list.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (_resultsScroll != null)
            {
                _resultsScroll.ScrollChanged += OnResultsScrollChanged;
                _resultsScrollHooked = true;
            }
        }

        // AGENTS 5.2 例外：滚动位置是纯视觉状态；接近底部时通知 VM 加载下一页
        private void OnResultsScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            var content = _viewModel == null ? null : _viewModel.Content;
            if (content == null || _resultsScroll == null)
            {
                return;
            }

            if (_resultsScroll.Offset.Y + _resultsScroll.Viewport.Height
                >= _resultsScroll.Extent.Height - NearBottomThreshold)
            {
                content.RequestMoreCommand.Execute(null);
            }
        }
    }
}
