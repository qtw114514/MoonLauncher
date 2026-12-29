using System;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class WidgetPaddingConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string text = value as string;
            switch (text)
            {
                case "sm": return new Thickness(ThemeTokens.SpacingItem);
                case "md": return new Thickness(ThemeTokens.SpacingCard);
                default: return new Thickness(0);
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class WidgetDirectionConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool horizontal = string.Equals(value as string, "horizontal", StringComparison.OrdinalIgnoreCase);
            return Equals(parameter as string, "horizontal") ? horizontal : !horizontal;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class WidgetTextBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value is bool light && light ? "Brush.AccentForeground" : "Brush.TextPrimary";
            object resource;
            if (Application.Current != null && Application.Current.Resources.TryGetValue(key, out resource))
            {
                return resource;
            }

            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class WidgetBadgeBackgroundConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value is bool accent && accent ? "Brush.AccentSoft" : "Brush.SurfaceSubtle";
            object resource;
            if (Application.Current != null && Application.Current.Resources.TryGetValue(key, out resource))
            {
                return resource;
            }

            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class WidgetBadgeForegroundConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value is bool accent && accent ? "Brush.AccentText" : "Brush.TextSecondary";
            object resource;
            if (Application.Current != null && Application.Current.Resources.TryGetValue(key, out resource))
            {
                return resource;
            }

            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class WidgetOverlayVerticalAlignmentConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool overlay && overlay ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class WidgetScrimBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            object resource;
            if (Application.Current != null && Application.Current.Resources.TryGetValue("Brush.Scrim", out resource))
            {
                var brush = resource as SolidColorBrush;
                if (brush != null)
                {
                    Color color = brush.Color;
                    var gradient = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    };
                    gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0));
                    gradient.GradientStops.Add(new GradientStop(Color.FromArgb(96, color.R, color.G, color.B), 0.55));
                    gradient.GradientStops.Add(new GradientStop(Color.FromArgb(204, color.R, color.G, color.B), 1));
                    return gradient;
                }
            }

            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
