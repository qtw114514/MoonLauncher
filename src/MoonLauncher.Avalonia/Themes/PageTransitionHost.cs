using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Multiplayer;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Widgets;

namespace MoonLauncher.Avalonia.Themes
{
    public sealed class PageTransitionHost : Grid
    {
        private const double ExitDurationSeconds = 0.14;
        private const double EnterOffsetX = 24;
        private const double ExitOffsetX = 16;
        private const double FallbackOffsetY = 12;

        public static readonly StyledProperty<object> CurrentViewProperty =
            AvaloniaProperty.Register<PageTransitionHost, object>(nameof(CurrentView));

        private readonly Dictionary<Type, Control> _viewCache = new Dictionary<Type, Control>();
        private readonly TimeSpan _enterDuration = TimeSpan.FromSeconds(ThemeTokens.DurationPanelSeconds);
        private readonly TimeSpan _exitDuration = TimeSpan.FromSeconds(ExitDurationSeconds);

        private Control _activeView;
        private Control _transitionFromView;
        private object _activeContent;
        private CancellationTokenSource _transitionCts;
        private int _transitionVersion;

        public object CurrentView
        {
            get { return GetValue(CurrentViewProperty); }
            set { SetValue(CurrentViewProperty, value); }
        }

        public async Task PrewarmAsync(object content, CancellationToken ct)
        {
            if (ct.IsCancellationRequested || content == null || this.GetVisualRoot() == null)
            {
                return;
            }

            Control view = GetOrCreateView(content);
            if (view == null || IsViewActiveOrTransitioning(view)
                || (view.Bounds.Width > 0 && view.Bounds.Height > 0))
            {
                return;
            }

            view.ZIndex = -1;
            view.IsHitTestVisible = false;
            view.Opacity = 0;
            view.IsVisible = true;

            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);

            if (!IsViewActiveOrTransitioning(view))
            {
                view.IsVisible = false;
                view.Opacity = 1;
                view.RenderTransform = null;
                view.IsHitTestVisible = true;
                view.ZIndex = 0;
            }
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (CurrentView != null && _activeView == null)
            {
                TransitionTo(CurrentView, false);
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == CurrentViewProperty && this.GetVisualRoot() != null)
            {
                TransitionTo(change.NewValue, true);
            }
        }

        private void TransitionTo(object nextContent, bool animate)
        {
            CancelActiveTransition();

            if (nextContent == null)
            {
                HideAllExcept(null);
                _activeView = null;
                _activeContent = null;
                return;
            }

            Control nextView = GetOrCreateView(nextContent);
            if (nextView == null)
            {
                return;
            }

            Control previousView = _activeView;
            object previousContent = _activeContent;
            _activeView = nextView;
            _activeContent = nextContent;

            if (!animate || previousView == null || ReferenceEquals(previousView, nextView) || IsReducedMotion())
            {
                HideAllExcept(nextView);
                ResetVisible(nextView);
                return;
            }

            int direction = ResolveDirection(previousContent, nextContent);
            int version = ++_transitionVersion;
            var cts = new CancellationTokenSource();
            _transitionCts = cts;
            var ignored = RunTransitionAsync(previousView, nextView, direction, version, cts.Token);
        }

        private async Task RunTransitionAsync(
            Control from,
            Control to,
            int direction,
            int version,
            CancellationToken ct)
        {
            _transitionFromView = from;
            HideAllExcept(from, to);

            double enterStartX = direction != 0 ? direction * EnterOffsetX : 0;
            double enterStartY = direction == 0 ? FallbackOffsetY : 0;
            double exitEndX = direction != 0 ? -direction * ExitOffsetX : 0;
            bool needsLayout = to.Bounds.Width <= 0 || to.Bounds.Height <= 0;

            from.IsVisible = true;
            from.IsHitTestVisible = false;
            from.ZIndex = 0;
            from.RenderTransform = new TranslateTransform();

            to.IsVisible = true;
            to.IsHitTestVisible = true;
            to.ZIndex = 1;
            to.Opacity = 0;
            to.RenderTransform = new TranslateTransform(enterStartX, enterStartY);

            if (needsLayout)
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
                if (ct.IsCancellationRequested || version != _transitionVersion)
                {
                    return;
                }
            }

            var enterEasing = new SplineEasing(0.16, 1, 0.3, 1);
            var exitEasing = new SplineEasing(0.4, 0, 1, 1);
            AvaloniaProperty offsetProperty = direction != 0
                ? TranslateTransform.XProperty
                : TranslateTransform.YProperty;

            from.Opacity = 0;
            to.Opacity = 1;
            to.RenderTransform = new TranslateTransform();

            Task exitTask = RunExitAsync(
                from,
                BuildSlideFade(_exitDuration, exitEasing, 1.0, 0.0, 0.0, exitEndX, offsetProperty),
                version,
                ct);
            Task enterTask = RunEnterAsync(
                to,
                BuildSlideFade(_enterDuration, enterEasing, 0.0, 1.0, direction != 0 ? enterStartX : enterStartY, 0.0, offsetProperty),
                version,
                ct);

            await Task.WhenAll(exitTask, enterTask);
            if (!ct.IsCancellationRequested && version == _transitionVersion)
            {
                _transitionFromView = null;
            }
        }

        private async Task RunExitAsync(Control from, Animation animation, int version, CancellationToken ct)
        {
            try
            {
                await animation.RunAsync(from, ct);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                if (!ct.IsCancellationRequested && version == _transitionVersion)
                {
                    from.IsVisible = false;
                    from.Opacity = 1;
                    from.RenderTransform = null;
                    from.IsHitTestVisible = true;
                    from.ZIndex = 0;
                }
            }
        }

        private async Task RunEnterAsync(Control to, Animation animation, int version, CancellationToken ct)
        {
            try
            {
                await animation.RunAsync(to, ct);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                if (!ct.IsCancellationRequested && version == _transitionVersion)
                {
                    ResetVisible(to);
                }
            }
        }

        private Control GetOrCreateView(object content)
        {
            Type key = content.GetType();
            Control existing;
            if (_viewCache.TryGetValue(key, out existing))
            {
                if (!ReferenceEquals(existing.DataContext, content))
                {
                    existing.DataContext = content;
                }

                return existing;
            }

            IDataTemplate template = this.FindDataTemplate(content);
            Control built = template == null ? null : template.Build(content);
            if (built == null)
            {
                return null;
            }

            built.DataContext = content;
            built.IsVisible = false;
            Children.Add(built);
            _viewCache[key] = built;
            return built;
        }

        private bool IsViewActiveOrTransitioning(Control view)
        {
            return ReferenceEquals(view, _activeView) || ReferenceEquals(view, _transitionFromView);
        }

        private void CancelActiveTransition()
        {
            _transitionVersion++;
            _transitionFromView = null;
            if (_transitionCts != null)
            {
                _transitionCts.Cancel();
                _transitionCts.Dispose();
                _transitionCts = null;
            }
        }

        private void HideAllExcept(Control keepA, Control keepB = null)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                if (ReferenceEquals(child, keepA) || ReferenceEquals(child, keepB))
                {
                    continue;
                }

                child.IsVisible = false;
                child.Opacity = 1;
                child.RenderTransform = null;
                child.IsHitTestVisible = true;
                child.ZIndex = 0;
            }
        }

        private static void ResetVisible(Control control)
        {
            control.IsVisible = true;
            control.Opacity = 1;
            control.RenderTransform = null;
            control.IsHitTestVisible = true;
            control.ZIndex = 0;
        }

        private bool IsReducedMotion()
        {
            Window window = this.FindAncestorOfType<Window>();
            return window != null && window.Classes.Contains("reduced-motion");
        }

        private static Animation BuildSlideFade(
            TimeSpan duration,
            Easing easing,
            double fromOpacity,
            double toOpacity,
            double fromOffset,
            double toOffset,
            AvaloniaProperty offsetProperty)
        {
            return new Animation
            {
                Duration = duration,
                Easing = easing,
                FillMode = FillMode.None,
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters =
                        {
                            new Setter(Visual.OpacityProperty, fromOpacity),
                            new Setter(offsetProperty, fromOffset),
                        },
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters =
                        {
                            new Setter(Visual.OpacityProperty, toOpacity),
                            new Setter(offsetProperty, toOffset),
                        },
                    },
                },
            };
        }

        private static int ResolveDirection(object fromContent, object toContent)
        {
            int fromRank = PageRank(fromContent);
            int toRank = PageRank(toContent);
            if (fromRank < 0 || toRank < 0 || fromRank == toRank)
            {
                return 0;
            }

            return toRank > fromRank ? 1 : -1;
        }

        private static int PageRank(object content)
        {
            if (content is HomeViewModel)
            {
                return 0;
            }

            if (content is VersionsViewModel || content is ContentViewModel)
            {
                return 1;
            }

            if (content is InstallGameViewModel)
            {
                return 2;
            }

            if (content is SettingsViewModel)
            {
                return 3;
            }

            if (content is MoreViewModel)
            {
                return 4;
            }

            if (content is WidgetsViewModel)
            {
                return 5;
            }

            if (content is MultiplayerViewModel)
            {
                return 6;
            }

            return -1;
        }
    }
}
