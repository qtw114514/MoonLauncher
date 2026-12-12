using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MoonLauncher.ViewModels.Settings;

namespace MoonLauncher.Wpf.Views.Settings
{
    public partial class SettingsView : UserControl
    {
        private const double ScrollAnimationMilliseconds = 160;

        private SettingsViewModel _viewModel;
        private ScrollViewer _settingsScroll;
        private bool _syncingScroll;
        private int _suppressSectionScrollCount;
        private int _scrollAnimation;

        public SettingsView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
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
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(JumpToTop));
            }
            else if (args.PropertyName == "SelectedSection")
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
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
                }));
            }
        }

        private void HookScroll()
        {
            if (_settingsScroll != null)
            {
                _settingsScroll.ScrollChanged -= OnScrollChanged;
            }

            _settingsScroll = SettingsScroll;
            if (_settingsScroll != null)
            {
                _settingsScroll.ScrollChanged += OnScrollChanged;
            }
        }

        private void OnScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            if (!_syncingScroll && args.VerticalChange != 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(UpdateActiveFromScroll));
            }
        }

        private void UpdateActiveFromScroll()
        {
            if (_viewModel == null || _settingsScroll == null || _syncingScroll
                || _settingsScroll.ViewportHeight <= 0 || _settingsScroll.ExtentHeight <= 0)
            {
                return;
            }

            List<Border> cards = FindSectionCards();
            if (cards.Count == 0)
            {
                return;
            }

            string active = null;
            for (int i = 0; i < cards.Count; i++)
            {
                Point top = cards[i].TranslatePoint(new Point(0, 0), _settingsScroll);
                if (top.Y <= 36)
                {
                    active = cards[i].Tag as string;
                }
            }

            double scrollableHeight = _settingsScroll.ExtentHeight - _settingsScroll.ViewportHeight;
            if (scrollableHeight > 6 && scrollableHeight - _settingsScroll.VerticalOffset <= 6)
            {
                active = cards[cards.Count - 1].Tag as string;
            }

            if (active == null || string.Equals(active, _viewModel.SelectedSection, StringComparison.Ordinal))
            {
                return;
            }

            _suppressSectionScrollCount++;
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
            if (_viewModel == null || _settingsScroll == null)
            {
                return;
            }

            Border card = FindSectionCards().FirstOrDefault(item => string.Equals(item.Tag as string, _viewModel.SelectedSection, StringComparison.Ordinal));
            if (card == null)
            {
                return;
            }

            Point top = card.TranslatePoint(new Point(0, 0), _settingsScroll);
            double target = _settingsScroll.VerticalOffset + top.Y - 18;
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
            _settingsScroll.ScrollToVerticalOffset(0);
        }

        private void AnimateScroll(double target, bool animate)
        {
            if (_settingsScroll == null)
            {
                return;
            }

            double max = Math.Max(0, _settingsScroll.ExtentHeight - _settingsScroll.ViewportHeight);
            target = Math.Max(0, Math.Min(max, target));
            double start = _settingsScroll.VerticalOffset;
            int generation = ++_scrollAnimation;
            if (!animate || Math.Abs(target - start) < 0.5)
            {
                _syncingScroll = false;
                _settingsScroll.ScrollToVerticalOffset(target);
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

                double progress = Math.Min(1, watch.Elapsed.TotalMilliseconds / ScrollAnimationMilliseconds);
                double eased = 1 - Math.Pow(1 - progress, 3);
                _settingsScroll.ScrollToVerticalOffset(start + (target - start) * eased);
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
            CollectSectionCards(this, cards);
            return cards;
        }

        private static void CollectSectionCards(DependencyObject parent, ICollection<Border> cards)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                var border = child as Border;
                if (border != null && border.Tag is string tag && tag.StartsWith("sec-", StringComparison.Ordinal)
                    && border.IsVisible)
                {
                    cards.Add(border);
                }

                CollectSectionCards(child, cards);
            }
        }
    }
}
