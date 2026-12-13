using System;
using System.Globalization;
using System.Windows.Data;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Wpf.Converters
{
    public sealed class PlayerKindConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return L.MultiplayerUi.PlayerKind(value as string);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
