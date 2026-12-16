using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Tui.Services
{
    public sealed class ImageDecoder : IImageDecoder
    {
        public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
        {
            return Task.FromResult<byte[]>(null);
        }

        public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
        {
            return Task.FromResult<byte[]>(null);
        }
    }
}
