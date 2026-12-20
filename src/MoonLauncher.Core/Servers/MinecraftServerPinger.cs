using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Servers
{
    public interface IMinecraftServerPinger
    {
        Task<ServerPingResult> QueryAsync(string host, int port, CancellationToken cancellationToken);
    }

    public sealed class MinecraftServerPinger : IMinecraftServerPinger
    {
        public const int DefaultPort = 25565;
        public const int DefaultTimeoutMilliseconds = 3000;
        public const int HandshakeProtocolVersion = 760;

        private const int MaxPacketBytes = 1 << 20;
        private const int MaxMotdChars = 512;

        private readonly int _timeoutMilliseconds;

        public MinecraftServerPinger() : this(DefaultTimeoutMilliseconds)
        {
        }

        public MinecraftServerPinger(int timeoutMilliseconds)
        {
            _timeoutMilliseconds = timeoutMilliseconds <= 0 ? DefaultTimeoutMilliseconds : timeoutMilliseconds;
        }

        public async Task<ServerPingResult> QueryAsync(string host, int port, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(host) || port < 1 || port > 65535)
            {
                return ServerPingResult.Offline();
            }

            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutCts.CancelAfter(_timeoutMilliseconds);
                var stopwatch = Stopwatch.StartNew();
                try
                {
                    using (var client = new TcpClient())
                    using (timeoutCts.Token.Register(() => CloseQuietly(client)))
                    {
                        // netstandard2.0 无 ConnectAsync(token) 重载；取消经注册回调关闭 client 中断连接
                        await client.ConnectAsync(host, port).ConfigureAwait(false);
                        using (NetworkStream stream = client.GetStream())
                        {
                            await WriteHandshakeAsync(stream, host, port, timeoutCts.Token).ConfigureAwait(false);
                            await WritePacketAsync(stream, 0x00, new byte[0], timeoutCts.Token).ConfigureAwait(false);
                            string json = await ReadStatusJsonAsync(stream, timeoutCts.Token).ConfigureAwait(false);
                            await WritePingAsync(stream, timeoutCts.Token).ConfigureAwait(false);
                            await ReadPongAsync(stream, timeoutCts.Token).ConfigureAwait(false);
                            stopwatch.Stop();
                            return ParseStatus(json, stopwatch.ElapsedMilliseconds);
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    return ServerPingResult.Offline();
                }
            }
        }

        private static void CloseQuietly(TcpClient client)
        {
            try
            {
                client.Close();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private static async Task WriteHandshakeAsync(NetworkStream stream, string host, int port, CancellationToken cancellationToken)
        {
            var payload = new MemoryStream();
            WriteVarInt(payload, 0x00);
            WriteVarInt(payload, HandshakeProtocolVersion);
            WriteString(payload, host);
            byte[] portBytes = BitConverter.GetBytes((ushort)port);
            payload.WriteByte(portBytes[1]);
            payload.WriteByte(portBytes[0]);
            WriteVarInt(payload, 0x01);
            await WritePacketAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        }

        private static async Task WritePingAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            var payload = new MemoryStream();
            WriteVarInt(payload, 0x01);
            byte[] stamp = BitConverter.GetBytes(DateTime.UtcNow.Ticks);
            payload.Write(stamp, 0, stamp.Length);
            await WritePacketAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        }

        private static async Task WritePacketAsync(NetworkStream stream, int packetId, byte[] body, CancellationToken cancellationToken)
        {
            var payload = new MemoryStream();
            WriteVarInt(payload, packetId);
            payload.Write(body, 0, body.Length);
            await WritePacketAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        }

        private static async Task WritePacketAsync(NetworkStream stream, MemoryStream payload, CancellationToken cancellationToken)
        {
            byte[] body = payload.ToArray();
            var header = new MemoryStream();
            WriteVarInt(header, body.Length);
            byte[] headerBytes = header.ToArray();
            await stream.WriteAsync(headerBytes, 0, headerBytes.Length, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private static async Task<string> ReadStatusJsonAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            int length = await ReadVarIntAsync(stream, cancellationToken).ConfigureAwait(false);
            if (length < 2 || length > MaxPacketBytes)
            {
                throw new InvalidDataException("bad status length");
            }

            byte[] packet = await ReadExactAsync(stream, length, cancellationToken).ConfigureAwait(false);
            int offset = 0;
            int packetId = ReadVarInt(packet, ref offset);
            if (packetId != 0x00)
            {
                throw new InvalidDataException("bad status packet id");
            }

            int textLength = ReadVarInt(packet, ref offset);
            if (textLength < 0 || textLength > MaxPacketBytes || offset + textLength > packet.Length)
            {
                throw new InvalidDataException("bad status json length");
            }

            return Encoding.UTF8.GetString(packet, offset, textLength);
        }

        private static async Task ReadPongAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            int length = await ReadVarIntAsync(stream, cancellationToken).ConfigureAwait(false);
            if (length < 9 || length > MaxPacketBytes)
            {
                throw new InvalidDataException("bad pong length");
            }

            byte[] packet = await ReadExactAsync(stream, length, cancellationToken).ConfigureAwait(false);
            int offset = 0;
            int packetId = ReadVarInt(packet, ref offset);
            if (packetId != 0x01)
            {
                throw new InvalidDataException("bad pong packet id");
            }
        }

        private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken cancellationToken)
        {
            var buffer = new byte[count];
            int read = 0;
            while (read < count)
            {
                int chunk = await stream.ReadAsync(buffer, read, count - read, cancellationToken).ConfigureAwait(false);
                if (chunk <= 0)
                {
                    throw new EndOfStreamException();
                }

                read += chunk;
            }

            return buffer;
        }

        private static async Task<int> ReadVarIntAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            int result = 0;
            for (int i = 0; i < 5; i++)
            {
                var one = new byte[1];
                int read = await stream.ReadAsync(one, 0, 1, cancellationToken).ConfigureAwait(false);
                if (read <= 0)
                {
                    throw new EndOfStreamException();
                }

                result |= (one[0] & 0x7F) << (7 * i);
                if ((one[0] & 0x80) == 0)
                {
                    return result;
                }
            }

            throw new InvalidDataException("varint too long");
        }

        private static int ReadVarInt(byte[] buffer, ref int offset)
        {
            int result = 0;
            for (int i = 0; i < 5 && offset < buffer.Length; i++)
            {
                byte current = buffer[offset++];
                result |= (current & 0x7F) << (7 * i);
                if ((current & 0x80) == 0)
                {
                    return result;
                }
            }

            throw new InvalidDataException("varint too long");
        }

        private static void WriteVarInt(Stream stream, int value)
        {
            uint remaining = unchecked((uint)value);
            while (true)
            {
                if ((remaining & ~0x7Fu) == 0)
                {
                    stream.WriteByte((byte)remaining);
                    return;
                }

                stream.WriteByte((byte)((remaining & 0x7F) | 0x80));
                remaining >>= 7;
            }
        }

        private static void WriteString(Stream stream, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            WriteVarInt(stream, bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }

        internal static ServerPingResult ParseStatus(string json, long latencyMilliseconds)
        {
            JNode root;
            try
            {
                root = JNode.Parse(json);
            }
            catch (Exception)
            {
                return ServerPingResult.Offline();
            }

            if (root == null || root.Type != JNodeType.Object)
            {
                return ServerPingResult.Offline();
            }

            string versionName = string.Empty;
            int protocol = 0;
            JNode version = root["version"];
            if (version != null && version.Type == JNodeType.Object)
            {
                versionName = NodeString(version["name"]) ?? string.Empty;
                protocol = (int)NodeNumber(version["protocol"]);
            }

            int online = 0;
            int max = 0;
            JNode players = root["players"];
            if (players != null && players.Type == JNodeType.Object)
            {
                online = (int)NodeNumber(players["online"]);
                max = (int)NodeNumber(players["max"]);
            }

            string motd = ExtractText(root["description"]);
            if (motd.Length > MaxMotdChars)
            {
                motd = motd.Substring(0, MaxMotdChars);
            }

            return ServerPingResult.Online(motd, versionName, protocol, online, max, latencyMilliseconds);
        }

        private static string NodeString(JNode node)
        {
            return node != null && node.Type == JNodeType.String ? node.AsString() : null;
        }

        private static double NodeNumber(JNode node)
        {
            return node != null && node.Type == JNodeType.Number ? node.AsNumber() : 0;
        }

        private static string ExtractText(JNode node)
        {
            if (node == null)
            {
                return string.Empty;
            }

            if (node.Type == JNodeType.String)
            {
                return node.AsString() ?? string.Empty;
            }

            if (node.Type != JNodeType.Object)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            AppendText(node, builder);
            return builder.ToString();
        }

        private static void AppendText(JNode node, StringBuilder builder)
        {
            if (node == null)
            {
                return;
            }

            if (node.Type == JNodeType.String)
            {
                string text = node.AsString();
                if (!string.IsNullOrEmpty(text))
                {
                    builder.Append(text);
                }

                return;
            }

            if (node.Type != JNodeType.Object)
            {
                return;
            }

            AppendText(node["text"], builder);
            JNode extra = node["extra"];
            if (extra != null && extra.Type == JNodeType.Array)
            {
                for (int i = 0; i < extra.Count; i++)
                {
                    AppendText(extra.Get(i), builder);
                }
            }
        }
    }
}
