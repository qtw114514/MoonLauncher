using System;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class WidgetPaddingConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string text = value as string;
            if (string.IsNullOrWhiteSpace(text))
            {
                return new Thickness(0);
            }

            switch (text.Trim().ToLowerInvariant())
            {
                case "xs": return new Thickness(6);
                case "sm": return new Thickness(10);
                case "md": return new Thickness(14);
                case "lg": return new Thickness(20);
            }

            string[] parts = text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            double[] numbers = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]))
                {
                    return new Thickness(0);
                }
            }

            if (numbers.Length == 1) return new Thickness(numbers[0]);
            if (numbers.Length == 2) return new Thickness(numbers[0], numbers[1]);
            if (numbers.Length == 4) return new Thickness(numbers[0], numbers[1], numbers[2], numbers[3]);
            return new Thickness(0);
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
                    return new SolidColorBrush(Color.FromArgb(184, color.R, color.G, color.B));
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
