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
            if (_resultsScroll != null && _resultsScroll.Viewport.Height > 0
                && _resultsScroll.Extent.Height <= _resultsScroll.Viewport.Height)
            {
                RequestMoreIfNeeded();
            }
        }

        private void HookResultsScroll()
        {
            var list = this.FindControl<ListBox>("ResultsList");
            ScrollViewer current = list == null
                ? null
                : list.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (ReferenceEquals(_resultsScroll, current))
            {
                return;
            }

            if (_resultsScroll != null)
            {
                _resultsScroll.ScrollChanged -= OnResultsScrollChanged;
            }

            _resultsScroll = current;
            if (_resultsScroll != null)
            {
                _resultsScroll.ScrollChanged += OnResultsScrollChanged;
            }
        }

        // AGENTS 5.2 例外：滚动位置是纯视觉状态，不进 VM
        private void OnResultsScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            if (_resultsScroll == null || _resultsScroll.Viewport.Height <= 0)
            {
                return;
            }

            if (_resultsScroll.Offset.Y + _resultsScroll.Viewport.Height
                >= _resultsScroll.Extent.Height - NearBottomThreshold)
            {
                RequestMoreIfNeeded();
            }
        }

        private void RequestMoreIfNeeded()
        {
            var content = _viewModel == null ? null : _viewModel.Content;
            if (content != null && content.CanLoadMore && !content.IsSearching && !content.IsLoadingMore)
            {
                content.RequestMoreCommand.Execute(null);
            }
        }
    }
}
