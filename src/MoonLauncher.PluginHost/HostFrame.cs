#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace MoonLauncher.PluginHost;

internal static class HostFrame
{
    public const int MaximumBytes = 1024 * 1024;

    public static async Task<byte[]?> ReadAsync(Stream stream)
    {
        var header = new List<byte>();
        byte[] singleByte = new byte[1];
        while (true)
        {
            int value = (await stream.ReadAsync(singleByte).ConfigureAwait(false)) == 0 ? -1 : singleByte[0];
            if (value < 0)
            {
                if (header.Count == 0)
                {
                    return null;
                }

                throw new EndOfStreamException("truncated frame header");
            }

            header.Add((byte)value);
            int count = header.Count;
            bool windowsEnd = count >= 4 && header[count - 4] == 13 && header[count - 3] == 10
                && header[count - 2] == 13 && header[count - 1] == 10;
            bool unixEnd = count >= 2 && header[count - 2] == 10 && header[count - 1] == 10;
            if (windowsEnd || unixEnd)
            {
                break;
            }

            if (count > 128)
            {
                throw new InvalidDataException("frame header is too large");
            }
        }

        string text = Encoding.ASCII.GetString(header.ToArray());
        string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != 1 || !lines[0].StartsWith("Content-Length: ", StringComparison.Ordinal)
            || !int.TryParse(lines[0].Substring(16), NumberStyles.None, CultureInfo.InvariantCulture, out int length)
            || length <= 0 || length > MaximumBytes)
        {
            throw new InvalidDataException("invalid frame length");
        }

        byte[] body = new byte[length];
        await stream.ReadExactlyAsync(body).ConfigureAwait(false);
        return body;
    }

    public static async Task WriteAsync(Stream stream, byte[] body)
    {
        if (body.Length == 0 || body.Length > MaximumBytes)
        {
            throw new InvalidDataException("invalid frame length");
        }

        byte[] header = Encoding.ASCII.GetBytes("Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
        await stream.WriteAsync(header).ConfigureAwait(false);
        await stream.WriteAsync(body).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }
}
