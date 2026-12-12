using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public sealed class ScaffoldingPacketResponse
    {
        private ScaffoldingPacketResponse(bool isOk, byte status, byte[] data)
        {
            IsOk = isOk;
            Status = status;
            Data = data ?? new byte[0];
        }

        public bool IsOk { get; private set; }

        public byte Status { get; private set; }

        public byte[] Data { get; private set; }

        public static ScaffoldingPacketResponse Ok(byte[] data)
        {
            return new ScaffoldingPacketResponse(true, 0, data);
        }

        public static ScaffoldingPacketResponse Fail(byte status, byte[] data)
        {
            return new ScaffoldingPacketResponse(false, status, data);
        }

        public static ScaffoldingPacketResponse FailText(byte status, string message)
        {
            return new ScaffoldingPacketResponse(false, status, Encoding.UTF8.GetBytes(message ?? string.Empty));
        }
    }

    internal sealed class ScaffoldingRequestFrame
    {
        public string Namespace { get; set; }

        public string Path { get; set; }

        public byte[] Body { get; set; }
    }

    internal sealed class ScaffoldingFrameTooLargeException : IOException
    {
        public ScaffoldingFrameTooLargeException(string message)
            : base(message)
        {
        }
    }

    internal static class ScaffoldingFrameCodec
    {
        public const int MaxBodySizeBytes = 2 * 1024 * 1024;
        public const byte StatusPayloadTooLarge = 33;
        public const byte StatusUnknownError = 255;

        public static byte[] EncodeRequest(string ns, string path, byte[] body)
        {
            if (!IsValidIdentifier(ns) || !IsValidIdentifier(path))
            {
                throw new ArgumentException("Invalid scaffolding protocol identifier.");
            }

            string kind = ns + ":" + path;
            byte[] kindBytes = Encoding.ASCII.GetBytes(kind);
            if (kindBytes.Length > byte.MaxValue)
            {
                throw new ArgumentException("Request kind exceeds 255 bytes.");
            }

            byte[] payload = body ?? new byte[0];
            if (payload.Length > MaxBodySizeBytes)
            {
                throw new ArgumentException("Request body exceeds maximum size.");
            }

            var frame = new byte[1 + kindBytes.Length + 4 + payload.Length];
            frame[0] = (byte)kindBytes.Length;
            Buffer.BlockCopy(kindBytes, 0, frame, 1, kindBytes.Length);
            WriteUInt32BigEndian(frame, 1 + kindBytes.Length, (uint)payload.Length);
            if (payload.Length > 0)
            {
                Buffer.BlockCopy(payload, 0, frame, 5 + kindBytes.Length, payload.Length);
            }

            return frame;
        }

        public static byte[] EncodeResponse(ScaffoldingPacketResponse response)
        {
            byte[] payload = response.Data ?? new byte[0];
            if (payload.Length > MaxBodySizeBytes)
            {
                throw new InvalidDataException("Response body exceeds maximum size.");
            }

            var frame = new byte[5 + payload.Length];
            frame[0] = response.IsOk ? (byte)0 : response.Status;
            WriteUInt32BigEndian(frame, 1, (uint)payload.Length);
            if (payload.Length > 0)
            {
                Buffer.BlockCopy(payload, 0, frame, 5, payload.Length);
            }

            return frame;
        }

        public static async Task<ScaffoldingRequestFrame> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
        {
            var kindLenBuf = new byte[1];
            bool gotHeader = await ReadExactOrEofAsync(stream, kindLenBuf, 0, 1, cancellationToken).ConfigureAwait(false);
            if (!gotHeader)
            {
                return null;
            }

            int kindLen = kindLenBuf[0];
            var kindBytes = new byte[kindLen];
            await ReadExactAsync(stream, kindBytes, 0, kindLen, cancellationToken).ConfigureAwait(false);
            string kind = Encoding.ASCII.GetString(kindBytes);
            string[] parts = kind.Split(':');
            if (parts.Length != 2 || !IsValidIdentifier(parts[0]) || !IsValidIdentifier(parts[1]))
            {
                throw new InvalidDataException("Invalid request kind.");
            }

            var sizeBuf = new byte[4];
            await ReadExactAsync(stream, sizeBuf, 0, 4, cancellationToken).ConfigureAwait(false);
            uint bodyLength = ReadUInt32BigEndian(sizeBuf, 0);
            if (bodyLength > MaxBodySizeBytes)
            {
                throw new ScaffoldingFrameTooLargeException("Request body exceeds the maximum allowed size.");
            }

            var body = new byte[(int)bodyLength];
            if (bodyLength > 0)
            {
                await ReadExactAsync(stream, body, 0, (int)bodyLength, cancellationToken).ConfigureAwait(false);
            }

            return new ScaffoldingRequestFrame
            {
                Namespace = parts[0],
                Path = parts[1],
                Body = body,
            };
        }

        public static async Task<ScaffoldingPacketResponse> ReadResponseAsync(Stream stream, CancellationToken cancellationToken)
        {
            var header = new byte[5];
            await ReadExactAsync(stream, header, 0, 5, cancellationToken).ConfigureAwait(false);
            byte status = header[0];
            uint bodyLength = ReadUInt32BigEndian(header, 1);
            if (bodyLength > MaxBodySizeBytes)
            {
                throw new ScaffoldingFrameTooLargeException("Response body exceeds the maximum allowed size.");
            }

            var body = new byte[(int)bodyLength];
            if (bodyLength > 0)
            {
                await ReadExactAsync(stream, body, 0, (int)bodyLength, cancellationToken).ConfigureAwait(false);
            }

            return status == 0
                ? ScaffoldingPacketResponse.Ok(body)
                : ScaffoldingPacketResponse.Fail(status, body);
        }

        public static bool IsValidIdentifier(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }

        public static uint ReadUInt32BigEndian(byte[] buffer, int offset)
        {
            return ((uint)buffer[offset] << 24)
                | ((uint)buffer[offset + 1] << 16)
                | ((uint)buffer[offset + 2] << 8)
                | buffer[offset + 3];
        }

        public static void WriteUInt32BigEndian(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        public static ushort ReadUInt16BigEndian(byte[] buffer, int offset)
        {
            return (ushort)((buffer[offset] << 8) | buffer[offset + 1]);
        }

        public static byte[] WriteUInt16BigEndian(ushort value)
        {
            return new[] { (byte)(value >> 8), (byte)(value & 0xFF) };
        }

        private static async Task<bool> ReadExactOrEofAsync(Stream stream, byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            int total = 0;
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer, offset + total, count - total, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    if (total == 0)
                    {
                        return false;
                    }

                    throw new EndOfStreamException("Unexpected end of scaffolding stream.");
                }

                total += read;
            }

            return true;
        }

        private static async Task ReadExactAsync(Stream stream, byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            int total = 0;
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer, offset + total, count - total, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new EndOfStreamException("Unexpected end of scaffolding stream.");
                }

                total += read;
            }
        }
    }
}
