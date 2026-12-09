using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Themes
{
    public sealed class PanelPageTransition : IPageTransition
    {
        private readonly TimeSpan _duration = TimeSpan.FromSeconds(ThemeTokens.DurationPanelSeconds);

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
            Window window = to.FindAncestorOfType<Window>();
            if (window != null && window.Classes.Contains("reduced-motion"))
            {
                to.Opacity = 1;
                return;
            }

            to.Opacity = 0;
            var fade = new Animation
            {
                Duration = _duration,
                Easing = new SplineEasing(
                    ThemeTokens.EaseControlX1,
                    ThemeTokens.EaseControlY1,
                    ThemeTokens.EaseControlX2,
                    ThemeTokens.EaseControlY2),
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

            try
            {
                await fade.RunAsync(to, cancellationToken);
            }
            finally
            {
                to.Opacity = 1;
            }
        }
    }
}
