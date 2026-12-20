using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class MinecraftServerPingerTests : IDisposable
    {
        private readonly FakeSlpServer _server = new FakeSlpServer();
        private readonly MinecraftServerPinger _pinger = new MinecraftServerPinger(5000);

        [Fact]
        public async Task QueryParsesStatusResponse()
        {
            _server.StatusJson = "{\"version\":{\"name\":\"1.20.4\",\"protocol\":765},"
                + "\"players\":{\"online\":150,\"max\":200},"
                + "\"description\":{\"text\":\"Hello\",\"extra\":[{\"text\":\" World\"}]}}";

            ServerPingResult result = await _pinger.QueryAsync("127.0.0.1", _server.Port, CancellationToken.None);

            Assert.True(result.IsOnline);
            Assert.Equal("1.20.4", result.VersionName);
            Assert.Equal(765, result.Protocol);
            Assert.Equal(150, result.OnlinePlayers);
            Assert.Equal(200, result.MaxPlayers);
            Assert.Equal("Hello World", result.Motd);
            Assert.True(result.LatencyMilliseconds >= 0);
            Assert.True(_server.HandshakeSeen);
            Assert.Equal("127.0.0.1", _server.LastHost);
            Assert.Equal(_server.Port, _server.LastPort);
        }

        [Fact]
        public async Task QueryReturnsOfflineWhenServerCloses()
        {
            _server.StatusJson = null;
            ServerPingResult result = await _pinger.QueryAsync("127.0.0.1", _server.Port, CancellationToken.None);
            Assert.False(result.IsOnline);
        }

        [Fact]
        public async Task QueryReturnsOfflineForClosedPort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            ServerPingResult result = await _pinger.QueryAsync("127.0.0.1", port, CancellationToken.None);
            Assert.False(result.IsOnline);
        }

        [Fact]
        public async Task QueryReturnsOfflineForInvalidInput()
        {
            Assert.False((await _pinger.QueryAsync(null, 25565, CancellationToken.None)).IsOnline);
            Assert.False((await _pinger.QueryAsync("example.com", 0, CancellationToken.None)).IsOnline);
            Assert.False((await _pinger.QueryAsync("example.com", 70000, CancellationToken.None)).IsOnline);
        }

        [Fact]
        public async Task QueryReturnsOfflineWhenPongExceedsNineBytes()
        {
            _server.StatusJson = "{\"version\":{\"name\":\"1.20.4\",\"protocol\":765},"
                + "\"players\":{\"online\":1,\"max\":20},\"description\":{\"text\":\"Hi\"}}";
            _server.PongExtraBytes = (1 << 20) + 16;

            ServerPingResult result = await _pinger.QueryAsync("127.0.0.1", _server.Port, CancellationToken.None);

            Assert.False(result.IsOnline);
        }

        [Fact]
        public async Task QueryHonoursExternalCancellationInsteadOfHanging()
        {
            _server.HangAfterHandshake = true;
            using (var cts = new CancellationTokenSource(300))
            {
                Task<ServerPingResult> query = _pinger.QueryAsync("127.0.0.1", _server.Port, cts.Token);
                Task completed = await Task.WhenAny(query, Task.Delay(5000));
                Assert.Same(query, completed);
            }
        }

        [Fact]
        public async Task QueryTimesOutInsteadOfHangingOnSilentServer()
        {
            _server.HangAfterHandshake = true;
            var pinger = new MinecraftServerPinger(300);

            Task<ServerPingResult> query = pinger.QueryAsync("127.0.0.1", _server.Port, CancellationToken.None);
            Task completed = await Task.WhenAny(query, Task.Delay(5000));

            Assert.Same(query, completed);
            Assert.False((await query).IsOnline);
        }

        public void Dispose()
        {
            _server.Dispose();
        }
    }

    internal sealed class FakeSlpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();

        public FakeSlpServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Task.Run(AcceptLoop);
        }

        public int Port { get; private set; }

        public string StatusJson { get; set; }

        public bool HandshakeSeen { get; private set; }

        public string LastHost { get; private set; }

        public int LastPort { get; private set; }

        public int PongExtraBytes { get; set; }

        public bool HangAfterHandshake { get; set; }

        private void AcceptLoop()
        {
            while (!_shutdown.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    return;
                }
                catch (InvalidOperationException)
                {
                    return;
                }

                Task.Run(() => HandleClient(client));
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    int packetLength = ReadVarInt(stream);
                    byte[] handshake = ReadExact(stream, packetLength);
                    int offset = 0;
                    ReadVarInt(handshake, ref offset);
                    ReadVarInt(handshake, ref offset);
                    LastHost = ReadString(handshake, ref offset);
                    LastPort = (handshake[offset] << 8) | handshake[offset + 1];
                    offset += 2;
                    int nextState = ReadVarInt(handshake, ref offset);
                    HandshakeSeen = nextState == 1;
                    if (StatusJson == null || HangAfterHandshake)
                    {
                        return;
                    }

                    int requestLength = ReadVarInt(stream);
                    ReadExact(stream, requestLength);
                    WriteStatusResponse(stream, StatusJson);

                    int pingLength = ReadVarInt(stream);
                    byte[] ping = ReadExact(stream, pingLength);
                    WritePong(stream, ping);
                }
            }
            catch (Exception)
            {
            }
        }

        private static void WriteStatusResponse(NetworkStream stream, string json)
        {
            byte[] jsonBytes = Encoding.UTF8.GetBytes(json);
            var body = new MemoryStream();
            WriteVarInt(body, 0x00);
            WriteVarInt(body, jsonBytes.Length);
            body.Write(jsonBytes, 0, jsonBytes.Length);
            WritePacket(stream, body.ToArray());
        }

        private void WritePong(NetworkStream stream, byte[] pingPacket)
        {
            var body = new MemoryStream();
            body.Write(pingPacket, 0, pingPacket.Length);
            for (int i = 0; i < PongExtraBytes; i++)
            {
                body.WriteByte(0);
            }

            WritePacket(stream, body.ToArray());
        }

        private static void WritePacket(NetworkStream stream, byte[] body)
        {
            var header = new MemoryStream();
            WriteVarInt(header, body.Length);
            byte[] headerBytes = header.ToArray();
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static int ReadVarInt(NetworkStream stream)
        {
            int result = 0;
            for (int i = 0; i < 5; i++)
            {
                int value = stream.ReadByte();
                if (value < 0)
                {
                    throw new EndOfStreamException();
                }

                result |= (value & 0x7F) << (7 * i);
                if ((value & 0x80) == 0)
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

        private static string ReadString(byte[] buffer, ref int offset)
        {
            int length = ReadVarInt(buffer, ref offset);
            string value = Encoding.UTF8.GetString(buffer, offset, length);
            offset += length;
            return value;
        }

        private static byte[] ReadExact(NetworkStream stream, int count)
        {
            var buffer = new byte[count];
            int read = 0;
            while (read < count)
            {
                int chunk = stream.Read(buffer, read, count - read);
                if (chunk <= 0)
                {
                    throw new EndOfStreamException();
                }

                read += chunk;
            }

            return buffer;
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

        public void Dispose()
        {
            _shutdown.Cancel();
            try
            {
                _listener.Stop();
            }
            catch (Exception)
            {
            }
        }
    }
}
