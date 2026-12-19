using System;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class BytesToBitmapConverter : IValueConverter
    {
        private static readonly ConditionalWeakTable<byte[], Bitmap> Cache = new ConditionalWeakTable<byte[], Bitmap>();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            byte[] bytes = value as byte[];
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }

            if (Cache.TryGetValue(bytes, out Bitmap cached))
            {
                return cached;
            }

            try
            {
                using (var stream = new MemoryStream(bytes, false))
                {
                    var bitmap = new Bitmap(stream);
                    Cache.AddOrUpdate(bytes, bitmap);
                    return bitmap;
                }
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
