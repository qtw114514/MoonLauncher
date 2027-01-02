using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.Avalonia.Services.Motion;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Settings;

namespace MoonLauncher.Avalonia.Views
{
    public partial class SettingsView : UserControl
    {
        private Stopwatch _scrollWatch;

        private SettingsViewModel _viewModel;
        private ScrollViewer _settingsScroll;
        private bool _syncingScroll;
        private int _suppressSectionScrollCount;
        private int _scrollAnimation;

        public SettingsView()
        {
            AvaloniaXamlLoader.Load(this);
            DataContextChanged += OnDataContextChanged;
        }

        // AGENTS 5.2 例外：设置页左侧分类导航与右侧滚动位置联动属于纯视觉状态
        private void OnDataContextChanged(object sender, EventArgs args)
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }

            _viewModel = DataContext as SettingsViewModel;
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            }

            HookScroll();
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "SelectedMode" || args.PropertyName == "IsCommonMode"
                || args.PropertyName == "IsAdvancedMode")
            {
                Dispatcher.UIThread.Post(JumpToTop, DispatcherPriority.Loaded);
            }
            else if (args.PropertyName == "SelectedSection")
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_suppressSectionScrollCount > 0)
                    {
                        _suppressSectionScrollCount--;
                        return;
                    }

                    if (!_syncingScroll)
                    {
                        ScrollToSelectedSection();
                    }
                }, DispatcherPriority.Loaded);
            }
        }

        private void HookScroll()
        {
            if (_settingsScroll != null)
            {
                _settingsScroll.PropertyChanged -= OnScrollPropertyChanged;
            }

            _settingsScroll = this.FindControl<ScrollViewer>("SettingsScroll");
            if (_settingsScroll != null)
            {
                _settingsScroll.PropertyChanged += OnScrollPropertyChanged;
            }
        }

        private void OnScrollPropertyChanged(object sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == ScrollViewer.OffsetProperty && !_syncingScroll)
            {
                Dispatcher.UIThread.Post(UpdateActiveFromScroll, DispatcherPriority.Background);
            }
        }

        private void UpdateActiveFromScroll()
        {
            if (_viewModel == null || _settingsScroll == null || _syncingScroll)
            {
                return;
            }

            List<Border> cards = FindSectionCards();
            if (cards.Count == 0)
            {
                return;
            }

            double offset = _settingsScroll.Offset.Y;
            double viewport = _settingsScroll.Viewport.Height;
            double extent = _settingsScroll.Extent.Height;
            string active = null;
            for (int i = 0; i < cards.Count; i++)
            {
                Point? top = cards[i].TranslatePoint(new Point(0, 0), _settingsScroll);
                if (top != null && top.Value.Y <= 36)
                {
                    active = cards[i].Tag as string;
                }
            }

            if (extent - viewport - offset <= 6)
            {
                active = cards[cards.Count - 1].Tag as string;
            }

            if (active == null || string.Equals(active, _viewModel.SelectedSection, StringComparison.Ordinal))
            {
                return;
            }

            string previous = _viewModel.SelectedSection;
            _suppressSectionScrollCount++;
            _syncingScroll = true;
            try
            {
                _viewModel.SelectSection(active);
                if (string.Equals(_viewModel.SelectedSection, previous, StringComparison.Ordinal))
                {
                    _suppressSectionScrollCount--;
                }
            }
            finally
            {
                _syncingScroll = false;
            }
        }

        private void ScrollToSelectedSection()
        {
            if (_viewModel == null)
            {
                return;
            }

            Border card = FindSectionCards().FirstOrDefault(item => string.Equals(item.Tag as string, _viewModel.SelectedSection, StringComparison.Ordinal));
            if (card == null || _settingsScroll == null)
            {
                return;
            }

            Point? top = card.TranslatePoint(new Point(0, 0), _settingsScroll);
            if (top == null)
            {
                return;
            }

            double target = _settingsScroll.Offset.Y + top.Value.Y - 18;
            AnimateScroll(target, !_viewModel.IsMotionReduced);
        }

        private void JumpToTop()
        {
            if (_settingsScroll == null)
            {
                return;
            }

            _scrollAnimation++;
            _syncingScroll = false;
            _settingsScroll.Offset = new Vector(0, 0);
        }

        private void AnimateScroll(double target, bool animate)
        {
            if (_settingsScroll == null)
            {
                return;
            }

            double max = Math.Max(0, _settingsScroll.Extent.Height - _settingsScroll.Viewport.Height);
            target = Math.Max(0, Math.Min(max, target));
            double start = _settingsScroll.Offset.Y;
            int generation = ++_scrollAnimation;
            if (!animate || Math.Abs(target - start) < 0.5)
            {
                _syncingScroll = false;
                _settingsScroll.Offset = new Vector(0, target);
                return;
            }

            _syncingScroll = true;
            TopLevel topLevel = TopLevel.GetTopLevel(_settingsScroll);
            if (topLevel == null)
            {
                _settingsScroll.Offset = new Vector(0, target);
                _syncingScroll = false;
                return;
            }

            var curve = new PhysicsSpringEasing(
                ThemeTokens.SpringResponseScrollSeconds,
                ThemeTokens.SpringDampingScroll);
            double durationSeconds = curve.DurationSeconds;
            _scrollWatch = Stopwatch.StartNew();
            topLevel.RequestAnimationFrame(timestamp =>
                StepScroll(generation, target, start, durationSeconds, _scrollWatch.Elapsed.TotalSeconds, curve, topLevel));
        }

        private void StepScroll(int generation, double target, double start, double durationSeconds, double elapsedSeconds, PhysicsSpringEasing curve, TopLevel topLevel)
        {
            if (generation != _scrollAnimation || _settingsScroll == null)
            {
                return;
            }

            double progress = Math.Min(1, elapsedSeconds / durationSeconds);
            double eased = curve.Ease(progress);
            _settingsScroll.Offset = new Vector(0, start + (target - start) * eased);
            if (progress >= 1)
            {
                _syncingScroll = false;
                return;
            }

            topLevel.RequestAnimationFrame(timestamp =>
                StepScroll(generation, target, start, durationSeconds, _scrollWatch.Elapsed.TotalSeconds, curve, topLevel));
        }

        private List<Border> FindSectionCards()
        {
            var cards = new List<Border>();
            foreach (Visual visual in this.GetVisualDescendants())
            {
                var border = visual as Border;
                if (border != null && border.Tag is string tag && tag.StartsWith("sec-", StringComparison.Ordinal)
                    && border.IsEffectivelyVisible)
                {
                    cards.Add(border);
                }
            }

            return cards;
        }

        private void OnWidgetsCardDragOver(object sender, global::Avalonia.Input.DragEventArgs args)
        {
            args.DragEffects = args.Data.Contains(global::Avalonia.Input.DataFormats.Files)
                ? global::Avalonia.Input.DragDropEffects.Copy
                : global::Avalonia.Input.DragDropEffects.None;
            args.Handled = true;
        }

        private void OnWidgetsCardDrop(object sender, global::Avalonia.Input.DragEventArgs args)
        {
            args.Handled = true;
            var vm = DataContext as MoonLauncher.ViewModels.Settings.SettingsViewModel;
            var list = vm == null ? null : vm.WidgetList;
            if (list == null || args.Data.GetFiles() == null)
            {
                return;
            }

            var paths = new List<string>();
            foreach (var file in args.Data.GetFiles())
            {
                paths.Add(file.Path.LocalPath);
            }

            string preferred = MoonLauncher.ViewModels.Ui.Widgets.WidgetsViewModel.SelectPreferredInstallFile(paths);
            if (preferred != null)
            {
                list.InstallFileCommand.Execute(preferred);
            }
        }
    }
}
