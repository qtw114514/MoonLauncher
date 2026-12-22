using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Views
{
    public partial class DownloadView : UserControl
    {
        private const double NearBottomThreshold = 100;
        private const double EntranceOffsetY = 12;
        private const int EntranceDurationMs = 220;
        private const int EntranceStaggerMs = 20;
        private const int EntranceMaxStaggerSteps = 10;
        private const double EntranceBatchResetMs = 160;
        private const int MaxTrackedAnimatedItems = 4000;

        private VersionsViewModel _viewModel;
        private ScrollViewer _resultsScroll;
        private ListBox _resultsList;
        private readonly HashSet<SearchResultRow> _animatedItems = new HashSet<SearchResultRow>();
        private readonly Dictionary<Control, CancellationTokenSource> _containerAnimations = new Dictionary<Control, CancellationTokenSource>();
        private DateTime _lastEntranceUtc = DateTime.MinValue;
        private int _staggerStep;

        public DownloadView()
        {
            AvaloniaXamlLoader.Load(this);
            DataContextChanged += OnDataContextChanged;
            LayoutUpdated += OnLayoutUpdated;
            Unloaded += OnUnloaded;
        }

        private void OnDataContextChanged(object sender, EventArgs args)
        {
            _viewModel = DataContext as VersionsViewModel;
        }

        private void OnUnloaded(object sender, EventArgs args)
        {
            _animatedItems.Clear();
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
            if (!ReferenceEquals(_resultsList, list))
            {
                if (_resultsList != null)
                {
                    _resultsList.ContainerPrepared -= OnResultsContainerPrepared;
                }

                _resultsList = list;
                if (_resultsList != null)
                {
                    _resultsList.ContainerPrepared += OnResultsContainerPrepared;
                }
            }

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

        private void OnResultsContainerPrepared(object sender, ContainerPreparedEventArgs args)
        {
            Control container = args.Container;
            if (container == null || !(container.DataContext is SearchResultRow row))
            {
                return;
            }

            if (_animatedItems.Count >= MaxTrackedAnimatedItems)
            {
                _animatedItems.Clear();
            }

            if (!_animatedItems.Add(row) || IsReducedMotion())
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            if ((now - _lastEntranceUtc).TotalMilliseconds > EntranceBatchResetMs)
            {
                _staggerStep = 0;
            }

            _lastEntranceUtc = now;
            int delayMs = Math.Min(_staggerStep, EntranceMaxStaggerSteps) * EntranceStaggerMs;
            _staggerStep++;
            var ignored = PlayEntranceAsync(container, row, delayMs);
        }

        private async Task PlayEntranceAsync(Control container, SearchResultRow expectedRow, int delayMs)
        {
            CancellationTokenSource previous;
            if (_containerAnimations.TryGetValue(container, out previous))
            {
                previous.Cancel();
            }

            var cts = new CancellationTokenSource();
            _containerAnimations[container] = cts;
            CancellationToken token = cts.Token;

            Transitions savedTransitions = container.Transitions;
            container.Transitions = new Transitions();
            container.Opacity = 0;
            container.RenderTransform = new TranslateTransform(0, EntranceOffsetY);

            var animation = new Animation
            {
                Duration = TimeSpan.FromMilliseconds(EntranceDurationMs),
                Easing = new SplineEasing(
                    ThemeTokens.EaseControlX1,
                    ThemeTokens.EaseControlY1,
                    ThemeTokens.EaseControlX2,
                    ThemeTokens.EaseControlY2),
                FillMode = FillMode.None,
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters =
                        {
                            new Setter(Visual.OpacityProperty, 0.0),
                            new Setter(TranslateTransform.YProperty, EntranceOffsetY),
                        },
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters =
                        {
                            new Setter(Visual.OpacityProperty, 1.0),
                            new Setter(TranslateTransform.YProperty, 0.0),
                        },
                    },
                },
            };

            try
            {
                if (delayMs > 0)
                {
                    await Task.Delay(delayMs, token);
                }

                if (!ReferenceEquals(container.DataContext, expectedRow) || IsReducedMotion())
                {
                    return;
                }

                container.Opacity = 1;
                container.RenderTransform = new TranslateTransform(0, 0);
                await animation.RunAsync(container, token);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                CancellationTokenSource current;
                if (_containerAnimations.TryGetValue(container, out current) && ReferenceEquals(current, cts))
                {
                    _containerAnimations.Remove(container);
                    container.Opacity = 1;
                    container.RenderTransform = null;
                    container.Transitions = savedTransitions;
                }
                cts.Dispose();
            }
        }

        private bool IsReducedMotion()
        {
            Window window = this.FindAncestorOfType<Window>();
            return window != null && window.Classes.Contains("reduced-motion");
        }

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
