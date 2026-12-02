using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class VersionIconAssetConverter : IValueConverter
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string asset = value as string;
            if (string.IsNullOrEmpty(asset) || Path.GetFileName(asset) != asset)
            {
                return null;
            }

            Bitmap cached;
            if (Cache.TryGetValue(asset, out cached))
            {
                return cached;
            }

            try
            {
                var uri = new Uri("avares://MoonLauncher.Avalonia/Assets/Versions/" + asset, UriKind.Absolute);
                using (Stream stream = AssetLoader.Open(uri))
                {
                    cached = new Bitmap(stream);
                }

                Cache[asset] = cached;
                return cached;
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
