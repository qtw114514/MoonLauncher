using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class BoolNotConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool && !(bool)value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool && !(bool)value;
        }
    }
}
