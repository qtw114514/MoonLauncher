using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Views
{
    // 纯视觉：滑动选中胶囊的定位与位移动画
    public sealed class PillMover
    {
        private CancellationTokenSource _animation;

        public bool IsAnimating { get { return _animation != null; } }

        public async void Move(Border pill, Canvas canvas, Visual target, bool animate)
        {
            if (pill == null || canvas == null || target == null)
            {
                return;
            }

            Point? origin = target.TranslatePoint(new Point(0, 0), canvas);
            if (origin == null || target.Bounds.Width <= 0 || target.Bounds.Height <= 0)
            {
                return;
            }

            double x = origin.Value.X;
            double y = origin.Value.Y;
            double width = target.Bounds.Width;
            double height = target.Bounds.Height;

            double currentX = Canvas.GetLeft(pill);
            double currentY = Canvas.GetTop(pill);
            bool first = double.IsNaN(currentX) || pill.Opacity < 0.01;

            if (!animate || first)
            {
                Place(pill, x, y, width, height);
                return;
            }

            if (Math.Abs(currentX - x) < 0.5 && Math.Abs(currentY - y) < 0.5
                && Math.Abs(pill.Width - width) < 0.5 && Math.Abs(pill.Height - height) < 0.5)
            {
                return;
            }

            CancellationTokenSource previous = _animation;
            _animation = null;
            if (previous != null)
            {
                previous.Cancel();
            }

            var easing = new SplineEasing(ThemeTokens.EaseSpringX1, ThemeTokens.EaseSpringY1,
                ThemeTokens.EaseSpringX2, ThemeTokens.EaseSpringY2);
            var animation = new Animation
            {
                Duration = TimeSpan.FromSeconds(ThemeTokens.DurationTabPillSeconds),
                Easing = easing,
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters =
                        {
                            new Setter(Canvas.LeftProperty, currentX),
                            new Setter(Canvas.TopProperty, currentY),
                            new Setter(Layoutable.WidthProperty, pill.Width),
                            new Setter(Layoutable.HeightProperty, pill.Height),
                        },
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters =
                        {
                            new Setter(Canvas.LeftProperty, x),
                            new Setter(Canvas.TopProperty, y),
                            new Setter(Layoutable.WidthProperty, width),
                            new Setter(Layoutable.HeightProperty, height),
                        },
                    },
                },
            };

            var source = new CancellationTokenSource();
            _animation = source;
            try
            {
                await animation.RunAsync(pill, source.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                if (ReferenceEquals(_animation, source))
                {
                    _animation = null;
                }
            }

            if (!source.IsCancellationRequested)
            {
                Place(pill, x, y, width, height);
            }
        }

        private static void Place(Border pill, double x, double y, double width, double height)
        {
            Canvas.SetLeft(pill, x);
            Canvas.SetTop(pill, y);
            pill.Width = width;
            pill.Height = height;
            pill.Opacity = 1;
        }
    }
}
