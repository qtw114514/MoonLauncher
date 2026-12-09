using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Styling;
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
    public sealed class PanelPageTransition : IPageTransition
    {
        private const double ExitDurationSeconds = 0.14;
        private const double EnterOffsetX = 28;
        private const double ExitOffsetX = 18;
        private const double FallbackOffsetY = 12;

        private readonly TimeSpan _enterDuration = TimeSpan.FromSeconds(ThemeTokens.DurationPanelSeconds);
        private readonly TimeSpan _exitDuration = TimeSpan.FromSeconds(ExitDurationSeconds);

        public async Task Start(Visual from, Visual to, bool forward, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (to == null)
            {
                if (from != null)
                {
                    from.IsVisible = false;
                    from.Opacity = 1;
                    from.RenderTransform = null;
                }

                return;
            }

            if (from == null || ReferenceEquals(from, to))
            {
                to.IsVisible = true;
                to.Opacity = 1;
                to.RenderTransform = null;
                return;
            }

            Window window = to.FindAncestorOfType<Window>() ?? from.FindAncestorOfType<Window>();
            if (window != null && window.Classes.Contains("reduced-motion"))
            {
                from.IsVisible = false;
                from.Opacity = 1;
                from.RenderTransform = null;
                to.IsVisible = true;
                to.Opacity = 1;
                to.RenderTransform = null;
                return;
            }

            int direction = ResolveDirection(from, to);
            var enterEasing = new SplineEasing(0.16, 1, 0.3, 1);
            var exitEasing = new SplineEasing(0.4, 0, 1, 1);

            from.IsVisible = true;
            from.RenderTransform = new TranslateTransform();
            to.IsVisible = true;
            to.Opacity = 0;
            to.RenderTransform = new TranslateTransform();

            var tasks = new List<Task>(2);

            if (direction != 0)
            {
                double exitEndX = -direction * ExitOffsetX;
                double enterStartX = direction * EnterOffsetX;
                tasks.Add(BuildSlideFade(_exitDuration, exitEasing, 1.0, 0.0, 0.0, exitEndX, TranslateTransform.XProperty)
                    .RunAsync(from, cancellationToken));
                tasks.Add(BuildSlideFade(_enterDuration, enterEasing, 0.0, 1.0, enterStartX, 0.0, TranslateTransform.XProperty)
                    .RunAsync(to, cancellationToken));
            }
            else
            {
                tasks.Add(BuildSlideFade(_exitDuration, exitEasing, 1.0, 0.0, 0.0, 0.0, TranslateTransform.YProperty)
                    .RunAsync(from, cancellationToken));
                tasks.Add(BuildSlideFade(_enterDuration, enterEasing, 0.0, 1.0, FallbackOffsetY, 0.0, TranslateTransform.YProperty)
                    .RunAsync(to, cancellationToken));
            }

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    from.IsVisible = false;
                    from.Opacity = 1;
                    from.RenderTransform = null;
                    to.Opacity = 1;
                    to.RenderTransform = null;
                }
            }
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
                FillMode = FillMode.Forward,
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

        private static int ResolveDirection(Visual from, Visual to)
        {
            int fromRank = PageRank(ExtractContent(from));
            int toRank = PageRank(ExtractContent(to));
            if (fromRank < 0 || toRank < 0 || fromRank == toRank)
            {
                return 0;
            }

            return toRank > fromRank ? 1 : -1;
        }

        private static object ExtractContent(Visual visual)
        {
            if (visual is ContentPresenter presenter)
            {
                return presenter.Content;
            }

            return visual.DataContext;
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

            if (content is SettingsViewModel)
            {
                return 2;
            }

            if (content is MoreViewModel)
            {
                return 3;
            }

            if (content is WidgetsViewModel)
            {
                return 4;
            }

            if (content is MultiplayerViewModel)
            {
                return 5;
            }

            return -1;
        }
    }
}
