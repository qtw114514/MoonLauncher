using System;
using System.Globalization;
using System.Windows.Data;

namespace MoonLauncher.Wpf.Converters
{
    // VM 用 bool 表达状态，按钮可用性取反由转换器承担
    public sealed class NegateBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return !(value is bool && (bool)value);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return !(value is bool && (bool)value);
        }
    }
}
