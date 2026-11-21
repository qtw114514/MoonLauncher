using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class ImageDecoder : IImageDecoder
    {
        public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
        {
            if (source == null || source.Length == 0)
            {
                return Task.FromResult<byte[]>(null);
            }

            try
            {
                using (var input = new MemoryStream(source))
                using (var bitmap = new Bitmap(input))
                using (var output = new MemoryStream())
                {
                    bitmap.Save(output);
                    return Task.FromResult(output.ToArray());
                }
            }
            catch (Exception)
            {
                return Task.FromResult<byte[]>(null);
            }
        }
    }
}
