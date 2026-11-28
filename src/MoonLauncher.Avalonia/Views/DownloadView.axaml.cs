using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Game;

namespace MoonLauncher.Avalonia.Views
{
    public partial class DownloadView : UserControl
    {
        private const double NearBottomThreshold = 100;

        private readonly PillMover _pillMover = new PillMover();
        private VersionsViewModel _viewModel;
        private ScrollViewer _resultsScroll;
        private bool _resultsScrollHooked;

        public DownloadView()
        {
            AvaloniaXamlLoader.Load(this);
            DataContextChanged += OnDataContextChanged;
            LayoutUpdated += OnLayoutUpdated;
        }

        // 纯视觉：分类栏选中胶囊跟随当前分类
        private void OnDataContextChanged(object sender, EventArgs args)
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }

            _viewModel = DataContext as VersionsViewModel;
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            }

            Dispatcher.UIThread.Post(() => UpdatePill(false), DispatcherPriority.Loaded);
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "DownloadSection")
            {
                Dispatcher.UIThread.Post(() => UpdatePill(true), DispatcherPriority.Loaded);
            }
        }

        private void OnLayoutUpdated(object sender, EventArgs args)
        {
            HookResultsScroll();

            if (_pillMover.IsAnimating)
            {
                return;
            }

            UpdatePill(false);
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

        private void UpdatePill(bool animate)
        {
            Border pill = this.FindControl<Border>("RailPill");
            StackPanel stack = this.FindControl<StackPanel>("RailStack");
            if (pill == null || stack == null || _viewModel == null)
            {
                return;
            }

            Button target = null;
            foreach (Button button in stack.GetVisualDescendants().OfType<Button>())
            {
                if (string.Equals(button.Tag as string, _viewModel.DownloadSection, StringComparison.Ordinal))
                {
                    target = button;
                    break;
                }
            }

            _pillMover.Move(pill, pill.Parent as Canvas, target, animate);
        }
    }
}
