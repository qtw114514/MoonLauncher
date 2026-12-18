using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MoonLauncher.Core.Logging;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Multiplayer;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Widgets;

namespace MoonLauncher.Wpf.Themes
{
    public sealed class PageTransitionHost : Grid
    {
        private const double ExitDurationSeconds = 0.14;
        private const double EnterOffsetX = 24;
        private const double ExitOffsetX = 16;
        private const double FallbackOffsetY = 12;

        public static readonly DependencyProperty CurrentViewProperty = DependencyProperty.Register(
            nameof(CurrentView), typeof(object), typeof(PageTransitionHost),
            new FrameworkPropertyMetadata(null, OnCurrentViewChanged));

        public static readonly DependencyProperty IsMotionReducedProperty = DependencyProperty.Register(
            nameof(IsMotionReduced), typeof(bool), typeof(PageTransitionHost),
            new FrameworkPropertyMetadata(false, OnIsMotionReducedChanged));

        private readonly Dictionary<Type, FrameworkElement> _viewCache = new Dictionary<Type, FrameworkElement>();
        private readonly TimeSpan _enterDuration = TimeSpan.FromSeconds(ThemeTokens.DurationPanelSeconds);
        private readonly TimeSpan _exitDuration = TimeSpan.FromSeconds(ExitDurationSeconds);

        private FrameworkElement _activeView;
        private FrameworkElement _transitionFromView;
        private object _activeContent;
        private CancellationTokenSource _transitionCts;
        private Storyboard _activeStoryboard;
        private int _transitionVersion;

        public PageTransitionHost()
        {
            Loaded += OnLoaded;
        }

        public object CurrentView
        {
            get { return GetValue(CurrentViewProperty); }
            set { SetValue(CurrentViewProperty, value); }
        }

        public bool IsMotionReduced
        {
            get { return (bool)GetValue(IsMotionReducedProperty); }
            set { SetValue(IsMotionReducedProperty, value); }
        }

        public async Task PrewarmAsync(object content, CancellationToken ct)
        {
            if (ct.IsCancellationRequested || content == null || !IsLoaded)
            {
                return;
            }

            FrameworkElement view = GetOrCreateView(content);
            if (view == null || IsViewActiveOrTransitioning(view)
                || (view.ActualWidth > 0 && view.ActualHeight > 0))
            {
                return;
            }

            Panel.SetZIndex(view, -1);
            view.IsHitTestVisible = false;
            view.Opacity = 0;
            view.Visibility = Visibility.Visible;

            await Dispatcher.InvokeAsync(new Action(() => { }), DispatcherPriority.Render);

            if (!IsViewActiveOrTransitioning(view))
            {
                ResetHidden(view);
            }
        }

        private static void OnCurrentViewChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var host = (PageTransitionHost)sender;
            if (host.IsLoaded)
            {
                host.TransitionTo(args.NewValue, true);
            }
        }

        private static void OnIsMotionReducedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var host = (PageTransitionHost)sender;
            if ((bool)args.NewValue && host._activeView != null)
            {
                host.CancelActiveTransition();
                host.HideAllExcept(host._activeView);
                ResetVisible(host._activeView);
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs args)
        {
            if (CurrentView != null && _activeView == null)
            {
                TransitionTo(CurrentView, false);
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

            FrameworkElement nextView = GetOrCreateView(nextContent);
            if (nextView == null)
            {
                return;
            }

            FrameworkElement previousView = _activeView;
            object previousContent = _activeContent;
            _activeView = nextView;
            _activeContent = nextContent;

            if (!animate || previousView == null || ReferenceEquals(previousView, nextView) || IsMotionReduced)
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
            FrameworkElement from,
            FrameworkElement to,
            int direction,
            int version,
            CancellationToken ct)
        {
            _transitionFromView = from;
            HideAllExcept(from, to);

            double enterStartX = direction != 0 ? direction * EnterOffsetX : 0;
            double enterStartY = direction == 0 ? FallbackOffsetY : 0;
            double exitEndX = direction != 0 ? -direction * ExitOffsetX : 0;
            bool needsLayout = to.ActualWidth <= 0 || to.ActualHeight <= 0;

            from.Visibility = Visibility.Visible;
            from.IsHitTestVisible = false;
            Panel.SetZIndex(from, 0);
            from.Opacity = 1;
            from.RenderTransform = new TranslateTransform();

            to.Visibility = Visibility.Visible;
            to.IsHitTestVisible = true;
            Panel.SetZIndex(to, 1);
            to.Opacity = 0;
            to.RenderTransform = new TranslateTransform(enterStartX, enterStartY);

            if (needsLayout)
            {
                await Dispatcher.InvokeAsync(new Action(() => { }), DispatcherPriority.Render);
                if (ct.IsCancellationRequested || version != _transitionVersion)
                {
                    return;
                }
            }

            string offsetPath = direction != 0
                ? "(UIElement.RenderTransform).(TranslateTransform.X)"
                : "(UIElement.RenderTransform).(TranslateTransform.Y)";
            var storyboard = new Storyboard();
            AddAnimation(storyboard, from, "(UIElement.Opacity)", 1, 0, _exitDuration, 0.4, 0, 1, 1);
            AddAnimation(storyboard, from, offsetPath, 0, direction != 0 ? exitEndX : 0, _exitDuration, 0.4, 0, 1, 1);
            AddAnimation(storyboard, to, "(UIElement.Opacity)", 0, 1, _enterDuration, 0.16, 1, 0.3, 1);
            AddAnimation(storyboard, to, offsetPath, direction != 0 ? enterStartX : enterStartY, 0, _enterDuration, 0.16, 1, 0.3, 1);
            _activeStoryboard = storyboard;

            try
            {
                storyboard.Begin(this, true);
                await Task.Delay(_enterDuration, ct);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("page transition animation failed: " + ex.Message);
            }
            finally
            {
                if (!ct.IsCancellationRequested && version == _transitionVersion)
                {
                    try
                    {
                        storyboard.Remove(this);
                    }
                    catch (InvalidOperationException)
                    {
                    }

                    ResetHidden(from);
                    ResetVisible(to);
                    _transitionFromView = null;
                    _activeStoryboard = null;
                }
            }
        }

        private static void AddAnimation(
            Storyboard storyboard,
            FrameworkElement target,
            string propertyPath,
            double from,
            double to,
            TimeSpan duration,
            double x1,
            double y1,
            double x2,
            double y2)
        {
            var animation = new DoubleAnimationUsingKeyFrames
            {
                Duration = new Duration(duration),
            };
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(from, TimeSpan.Zero, new KeySpline(0, 0, 1, 1)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(to, duration, new KeySpline(x1, y1, x2, y2)));
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, new PropertyPath(propertyPath));
            storyboard.Children.Add(animation);
        }

        private FrameworkElement GetOrCreateView(object content)
        {
            Type key = content.GetType();
            FrameworkElement existing;
            if (_viewCache.TryGetValue(key, out existing))
            {
                if (!ReferenceEquals(existing.DataContext, content))
                {
                    existing.DataContext = content;
                }

                return existing;
            }

            DataTemplate template = TryFindResource(new DataTemplateKey(key)) as DataTemplate;
            FrameworkElement built = template == null ? null : template.LoadContent() as FrameworkElement;
            if (built == null)
            {
                return null;
            }

            built.DataContext = content;
            built.Visibility = Visibility.Collapsed;
            Children.Add(built);
            _viewCache[key] = built;
            return built;
        }

        private bool IsViewActiveOrTransitioning(FrameworkElement view)
        {
            return ReferenceEquals(view, _activeView) || ReferenceEquals(view, _transitionFromView);
        }

        private void CancelActiveTransition()
        {
            _transitionVersion++;
            _transitionFromView = null;
            if (_activeStoryboard != null)
            {
                _activeStoryboard.Remove(this);
                _activeStoryboard = null;
            }

            if (_transitionCts != null)
            {
                _transitionCts.Cancel();
                _transitionCts.Dispose();
                _transitionCts = null;
            }
        }

        private void HideAllExcept(FrameworkElement keepA, FrameworkElement keepB = null)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                FrameworkElement child = Children[i] as FrameworkElement;
                if (child == null || ReferenceEquals(child, keepA) || ReferenceEquals(child, keepB))
                {
                    continue;
                }

                ResetHidden(child);
            }
        }

        private static void ResetHidden(FrameworkElement view)
        {
            view.Visibility = Visibility.Collapsed;
            view.Opacity = 1;
            view.RenderTransform = null;
            view.IsHitTestVisible = true;
            Panel.SetZIndex(view, 0);
        }

        private static void ResetVisible(FrameworkElement view)
        {
            view.Visibility = Visibility.Visible;
            view.Opacity = 1;
            view.RenderTransform = null;
            view.IsHitTestVisible = true;
            Panel.SetZIndex(view, 0);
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
