using System;
using System.Globalization;
using System.Windows.Data;

namespace MoonLauncher.Wpf.Converters
{
    // 非空对象为 true；按钮可用态、头像可见态共用
    public sealed class NullToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value != null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
