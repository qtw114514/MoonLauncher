using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Plugins.Transport
{
    internal static class LengthPrefixedFrame
    {
        public const int DefaultMaximumBytes = 1024 * 1024;

        private static readonly Encoding HeaderEncoding = Encoding.ASCII;

        public static async Task<byte[]> ReadAsync(Stream stream, int maximumBytes, CancellationToken cancellationToken)
        {
            var header = new MemoryStream();
            int matched = 0;
            while (matched < 4)
            {
                int value = await ReadByteAsync(stream, cancellationToken).ConfigureAwait(false);
                if (value < 0)
                {
                    if (header.Length == 0)
                    {
                        return null;
                    }

                    throw new EndOfStreamException("truncated plugin frame header");
                }

                header.WriteByte((byte)value);
                byte[] bytes = header.GetBuffer();
                int length = (int)header.Length;
                bool windowsEnd = length >= 4 && bytes[length - 4] == 13 && bytes[length - 3] == 10
                    && bytes[length - 2] == 13 && bytes[length - 1] == 10;
                bool unixEnd = length >= 2 && bytes[length - 2] == 10 && bytes[length - 1] == 10;
                matched = windowsEnd ? 4 : (unixEnd ? 2 : 0);
                if (header.Length > 128 && matched == 0)
                {
                    throw new InvalidDataException("plugin frame header is too large");
                }
            }

            string headerText = HeaderEncoding.GetString(header.ToArray());
            string[] lines = headerText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length != 1 || !lines[0].StartsWith("Content-Length: ", StringComparison.Ordinal))
            {
                throw new InvalidDataException("plugin frame must contain one Content-Length header");
            }

            int contentLength;
            if (!int.TryParse(lines[0].Substring(16), NumberStyles.None, CultureInfo.InvariantCulture, out contentLength)
                || contentLength <= 0 || contentLength > maximumBytes)
            {
                throw new InvalidDataException("plugin frame length is invalid");
            }

            var content = new byte[contentLength];
            int offset = 0;
            while (offset < content.Length)
            {
                int read = await stream.ReadAsync(content, offset, content.Length - offset, cancellationToken).ConfigureAwait(false);
                if (read <= 0)
                {
                    throw new EndOfStreamException("truncated plugin frame body");
                }

                offset += read;
            }

            return content;
        }

        public static async Task WriteAsync(Stream stream, byte[] content, int maximumBytes, CancellationToken cancellationToken)
        {
            if (content == null || content.Length == 0 || content.Length > maximumBytes)
            {
                throw new InvalidDataException("plugin frame length is invalid");
            }

            byte[] header = HeaderEncoding.GetBytes("Content-Length: " + content.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
            await stream.WriteAsync(header, 0, header.Length, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(content, 0, content.Length, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ReadByteAsync(Stream stream, CancellationToken cancellationToken)
        {
            var buffer = new byte[1];
            int read = await stream.ReadAsync(buffer, 0, 1, cancellationToken).ConfigureAwait(false);
            return read == 0 ? -1 : buffer[0];
        }
    }
}
