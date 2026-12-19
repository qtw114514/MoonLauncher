using System.Threading.Tasks;

namespace MoonLauncher.Core.Accounts
{
    public interface ISkinImageDecoder
    {
        Task<SkinUploadData> DecodeForUploadAsync(byte[] source);

        Task<byte[]> EncodePreviewAsync(SkinPreviewFrame frame);

        Task<SkinPreviewFrame> DecodeForPreviewAsync(byte[] source, bool slim, int scaleFactor, double yawDegrees, double pitchDegrees);

        Task<bool> DetectSlimAsync(byte[] source);
    }

    public sealed class SkinUploadData
    {
        public byte[] PngBytes { get; set; }

        public bool IsSlim { get; set; }
    }
}
