using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Game;

namespace MoonLauncher.Wpf.Converters
{
    // IconKey 字符串或 VersionLoader 映射为图标 Style；key 缺失时回退 Icon.Cube
    public sealed class IconKeyConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value as string;
            if (key == null && value is VersionLoader)
            {
                key = LoaderIcons.KeyFor((VersionLoader)value);
            }

            if (string.IsNullOrEmpty(key))
            {
                key = LoaderIcons.Vanilla;
            }

            object resource = Resolve(key);
            if (resource == null && !string.Equals(key, "Icon.Cube", StringComparison.Ordinal))
            {
                resource = Resolve("Icon.Cube");
            }

            return resource;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }

        private static object Resolve(string key)
        {
            Application app = Application.Current;
            if (app == null)
            {
                return null;
            }

            return app.TryFindResource(key);
        }
    }
}
