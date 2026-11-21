using System;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Markup
{
    [MarkupExtensionReturnType(typeof(LinearGradientBrush))]
    public sealed class ThemeGradientBrushExtension : MarkupExtension
    {
        public string StartToken { get; set; }

        public string MiddleToken { get; set; }

        public string EndToken { get; set; }

        public double MiddleOffset { get; set; }

        public Point StartPoint { get; set; }

        public Point EndPoint { get; set; }

        public ThemeGradientBrushExtension()
        {
            MiddleOffset = 0.5;
            EndPoint = new Point(0, 1);
        }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = StartPoint,
                EndPoint = EndPoint
            };
            brush.GradientStops.Add(new GradientStop(HexBrushExtension.GetColor(StartToken), 0));
            brush.GradientStops.Add(new GradientStop(HexBrushExtension.GetColor(MiddleToken), MiddleOffset));
            brush.GradientStops.Add(new GradientStop(HexBrushExtension.GetColor(EndToken), 1));
            ThemeTokens.ThemeChanged += delegate
            {
                Action update = delegate
                {
                    var replacement = new LinearGradientBrush
                    {
                        StartPoint = StartPoint,
                        EndPoint = EndPoint
                    };
                    replacement.GradientStops.Add(new GradientStop(HexBrushExtension.GetColor(StartToken), 0));
                    replacement.GradientStops.Add(new GradientStop(HexBrushExtension.GetColor(MiddleToken), MiddleOffset));
                    replacement.GradientStops.Add(new GradientStop(HexBrushExtension.GetColor(EndToken), 1));
                    if (HexBrushExtension.ReplaceResource(brush, replacement))
                    {
                        brush = replacement;
                    }
                    else if (!brush.IsFrozen)
                    {
                        brush.GradientStops[0].Color = HexBrushExtension.GetColor(StartToken);
                        brush.GradientStops[1].Color = HexBrushExtension.GetColor(MiddleToken);
                        brush.GradientStops[2].Color = HexBrushExtension.GetColor(EndToken);
                    }
                };
                if (brush.CheckAccess())
                {
                    update();
                }
                else
                {
                    brush.Dispatcher.Invoke(update);
                }
            };
            return brush;
        }
    }
}
