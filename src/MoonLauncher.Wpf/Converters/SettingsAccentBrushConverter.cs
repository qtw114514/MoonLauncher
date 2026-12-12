using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace MoonLauncher.Wpf.Converters
{
    public sealed class SettingsAccentBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string text = value as string;
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            try
            {
                Brush brush = new BrushConverter().ConvertFromString(text) as Brush;
                if (brush != null && brush.CanFreeze)
                {
                    brush.Freeze();
                }

                return brush;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
