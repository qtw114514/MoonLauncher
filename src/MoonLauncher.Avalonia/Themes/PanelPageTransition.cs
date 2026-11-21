using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Avalonia.Styling;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Themes
{
    // 面板切入：下移 7px 淡入，对应设计稿 panel-in 关键帧
    public sealed class PanelPageTransition : IPageTransition
    {
        private readonly TimeSpan _duration =
            TimeSpan.FromSeconds(ThemeTokens.DurationPanelSeconds);

        public async Task Start(Visual from, Visual to, bool forward, CancellationToken cancellationToken)
        {
            if (from != null && !ReferenceEquals(from, to))
            {
                from.IsVisible = false;
                from.Opacity = 0;
            }

            if (to == null)
            {
                return;
            }

            to.IsVisible = true;

            var translate = to.RenderTransform as TranslateTransform;
            if (translate == null)
            {
                translate = new TranslateTransform();
                to.RenderTransform = translate;
                to.RenderTransformOrigin = RelativePoint.TopLeft;
            }

            translate.Y = 7;
            to.Opacity = 0;

            var easing = new SplineEasing(ThemeTokens.EaseControlX1, ThemeTokens.EaseControlY1,
                ThemeTokens.EaseControlX2, ThemeTokens.EaseControlY2);

            var fade = new Animation
            {
                Duration = _duration,
                Easing = easing,
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters = { new Setter(Visual.OpacityProperty, 0.0) },
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters = { new Setter(Visual.OpacityProperty, 1.0) },
                    },
                },
            };

            var slide = new Animation
            {
                Duration = _duration,
                Easing = easing,
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters = { new Setter(TranslateTransform.YProperty, 7.0) },
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters = { new Setter(TranslateTransform.YProperty, 0.0) },
                    },
                },
            };

            try
            {
                await Task.WhenAll(
                    fade.RunAsync(to, cancellationToken),
                    slide.RunAsync(translate, cancellationToken));
            }
            finally
            {
                to.Opacity = 1;
                translate.Y = 0;
            }
        }
    }
}
