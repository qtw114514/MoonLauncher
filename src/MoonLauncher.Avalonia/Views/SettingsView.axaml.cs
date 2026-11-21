using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Settings;

namespace MoonLauncher.Avalonia.Views
{
    public partial class SettingsView : UserControl
    {
        private readonly PillMover _pillMover = new PillMover();
        private SettingsViewModel _viewModel;
        private ScrollViewer _settingsScroll;
        private bool _syncingScroll;
        private bool _suppressSectionScroll;
        private int _scrollAnimation;

        public SettingsView()
        {
            AvaloniaXamlLoader.Load(this);
            DataContextChanged += OnDataContextChanged;
            LayoutUpdated += OnLayoutUpdated;
        }

        // 纯视觉：模式与分类导航的滑动胶囊跟随选中项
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
            Dispatcher.UIThread.Post(() => UpdatePills(false), DispatcherPriority.Loaded);
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "SelectedMode" || args.PropertyName == "IsCommonMode"
                || args.PropertyName == "IsAdvancedMode")
            {
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateModePill(true);
                    UpdateNavPill(false);
                    JumpToTop();
                }, DispatcherPriority.Loaded);
            }
            else if (args.PropertyName == "SelectedSection")
            {
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateNavPill(true);
                    if (_suppressSectionScroll)
                    {
                        _suppressSectionScroll = false;
                        return;
                    }

                    if (!_syncingScroll)
                    {
                        ScrollToSelectedSection();
                    }
                }, DispatcherPriority.Loaded);
            }
        }

        private void OnLayoutUpdated(object sender, EventArgs args)
        {
            if (_pillMover.IsAnimating)
            {
                return;
            }

            UpdatePills(false);
        }

        private void UpdatePills(bool animate)
        {
            UpdateModePill(animate);
            UpdateNavPill(animate);
        }

        private void UpdateModePill(bool animate)
        {
            Border pill = this.FindControl<Border>("ModePill");
            Button target = this.FindControl<Button>(_viewModel != null && _viewModel.IsCommonMode
                ? "CommonModeButton"
                : "AdvancedModeButton");
            if (pill == null || target == null || _viewModel == null)
            {
                return;
            }

            _pillMover.Move(pill, pill.Parent as Canvas, target, animate);
        }

        private void UpdateNavPill(bool animate)
        {
            if (_viewModel == null)
            {
                return;
            }

            Border commonPill = this.FindControl<Border>("CommonNavPill");
            Border advancedPill = this.FindControl<Border>("AdvancedNavPill");
            StackPanel commonStack = this.FindControl<StackPanel>("CommonNavStack");
            StackPanel advancedStack = this.FindControl<StackPanel>("AdvancedNavStack");
            if (commonPill == null || advancedPill == null)
            {
                return;
            }

            if (_viewModel.IsCommonMode)
            {
                advancedPill.Opacity = 0;
                Button target = FindNavButton(commonStack, _viewModel.SelectedSection);
                _pillMover.Move(commonPill, commonPill.Parent as Canvas, target, animate);
            }
            else
            {
                commonPill.Opacity = 0;
                Button target = FindNavButton(advancedStack, _viewModel.SelectedSection);
                _pillMover.Move(advancedPill, advancedPill.Parent as Canvas, target, animate);
            }
        }

        // 纯视觉：设置页左侧导航与右侧滚动区互相跟随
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
                if (top != null && top.Value.Y <= 30)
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

            _suppressSectionScroll = true;
            _syncingScroll = true;
            try
            {
                _viewModel.SelectSection(active);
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

            double target = _settingsScroll.Offset.Y + top.Value.Y - 16;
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
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            var watch = Stopwatch.StartNew();
            timer.Tick += (sender, args) =>
            {
                if (generation != _scrollAnimation || _settingsScroll == null)
                {
                    timer.Stop();
                    return;
                }

                double progress = Math.Min(1, watch.Elapsed.TotalMilliseconds / 220);
                double eased = 1 - Math.Pow(1 - progress, 3);
                _settingsScroll.Offset = new Vector(0, start + (target - start) * eased);
                if (progress >= 1)
                {
                    timer.Stop();
                    _syncingScroll = false;
                }
            };
            timer.Start();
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

        private static Button FindNavButton(StackPanel stack, string section)
        {
            if (stack == null)
            {
                return null;
            }

            for (int i = 0; i < stack.Children.Count; i++)
            {
                Button button = stack.Children[i] as Button;
                if (button != null && string.Equals(button.Tag as string, section, StringComparison.Ordinal))
                {
                    return button;
                }
            }

            return null;
        }
    }
}
