using System.IO;

namespace MoonLauncher.Core.Http
{
    // Stream 由调用方释放，释放时会连带释放底层响应
    public sealed class RangeStreamResult
    {
        public RangeStreamResult(Stream stream, int statusCode, long totalLength, bool acceptsRanges, string contentType)
        {
            Stream = stream;
            StatusCode = statusCode;
            TotalLength = totalLength;
            AcceptsRanges = acceptsRanges;
            ContentType = contentType;
        }

        public Stream Stream { get; private set; }

        public int StatusCode { get; private set; }

        // 从 Content-Range / Content-Length 解析，未知为 -1
        public long TotalLength { get; private set; }

        public bool AcceptsRanges { get; private set; }

        // 响应的 MediaType，可能为 null
        public string ContentType { get; private set; }
    }
}
