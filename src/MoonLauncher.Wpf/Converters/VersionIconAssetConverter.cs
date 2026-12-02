using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace MoonLauncher.Wpf.Converters
{
    public sealed class VersionIconAssetConverter : IValueConverter
    {
        private static readonly Dictionary<string, BitmapImage> Cache = new Dictionary<string, BitmapImage>(StringComparer.Ordinal);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string asset = value as string;
            if (string.IsNullOrEmpty(asset) || Path.GetFileName(asset) != asset)
            {
                return null;
            }

            BitmapImage image;
            if (Cache.TryGetValue(asset, out image))
            {
                return image;
            }

            try
            {
                image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri("pack://application:,,,/MoonLauncher.Wpf;component/Assets/Versions/" + asset, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                Cache[asset] = image;
                return image;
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
