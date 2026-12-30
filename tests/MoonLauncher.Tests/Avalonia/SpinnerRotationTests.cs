using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Xunit;

namespace MoonLauncher.Tests.Avalonia
{
    [Collection("AvaloniaHeadless")]
    public sealed class SpinnerRotationTests
    {
        [AvaloniaFact]
        public async Task SpinnerStyleAnimationRotatesRenderTransformAngle()
        {
            var style = new Style(x => x.Class("dl-spinner"));
            style.Setters.Add(new Setter(Visual.RenderTransformProperty, new RotateTransform(0)));
            style.Animations.Add(new Animation
            {
                Duration = TimeSpan.FromSeconds(0.9),
                IterationCount = IterationCount.Infinite,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(RotateTransform.AngleProperty, 0.0) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(RotateTransform.AngleProperty, 360.0) } },
                },
            });
            var path = new Path { Width = 24, Height = 24 };
            path.Classes.Add("dl-spinner");
            var window = new Window { Width = 100, Height = 100, Content = path };
            window.Styles.Add(style);
            window.Show();
            try
            {
                await Pump(120);
                double first = GetAngle(path.RenderTransform);
                await Pump(120);

                Assert.NotEqual(0, first);
                Assert.NotEqual(first, GetAngle(path.RenderTransform));
            }
            finally
            {
                window.Close();
            }
        }

        private static double GetAngle(ITransform transform)
        {
            if (transform is RotateTransform rotate)
            {
                return rotate.Angle;
            }

            double total = 0;
            if (transform is TransformGroup group)
            {
                foreach (Transform child in group.Children)
                {
                    total += GetAngle(child);
                }
            }

            return total;
        }

        private static async Task Pump(int milliseconds)
        {
            int elapsed = 0;
            while (elapsed < milliseconds)
            {
                await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                elapsed += 20;
            }
        }
    }
}
