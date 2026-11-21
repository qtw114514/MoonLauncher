using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Ui
{
    // 头像 / 图标经此以 byte[] 进 VM;VM 不碰 ImageSource 之类的 UI 类型
    public interface IImageDecoder
    {
        // 解码并等比缩放到 maxWidth 以内，输出 PNG 字节；源数据无法解码时返回 null
        Task<byte[]> DecodeAsync(byte[] source, int maxWidth);
    }
}
