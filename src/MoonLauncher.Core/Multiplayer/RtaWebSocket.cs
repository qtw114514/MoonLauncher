using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class RtaWebSocketMessage
    {
        public string Text { get; set; }

        public bool IsClose { get; set; }
    }

    public interface IRtaWebSocket
    {
        Task ConnectAsync(Uri uri, string subprotocol, CancellationToken cancellationToken);

        Task SendAsync(string text, CancellationToken cancellationToken);

        Task<RtaWebSocketMessage> ReceiveAsync(CancellationToken cancellationToken);

        Task CloseAsync(CancellationToken cancellationToken);
    }

    public interface IRtaWebSocketFactory
    {
        IRtaWebSocket Create();
    }

    public sealed class NetRtaWebSocketFactory : IRtaWebSocketFactory
    {
        public IRtaWebSocket Create()
        {
            return new NetRtaWebSocket();
        }
    }

    public sealed class NetRtaWebSocket : IRtaWebSocket, IDisposable
    {
        private readonly ClientWebSocket _socket = new ClientWebSocket();

        public Task ConnectAsync(Uri uri, string subprotocol, CancellationToken cancellationToken)
        {
            _socket.Options.AddSubProtocol(subprotocol);
            return _socket.ConnectAsync(uri, cancellationToken);
        }

        public Task SendAsync(string text, CancellationToken cancellationToken)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            return _socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken);
        }

        public async Task<RtaWebSocketMessage> ReceiveAsync(CancellationToken cancellationToken)
        {
            var buffer = new byte[16384];
            using (var stream = new MemoryStream())
            {
                while (true)
                {
                    WebSocketReceiveResult result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        return new RtaWebSocketMessage { IsClose = true };
                    }

                    if (result.MessageType == WebSocketMessageType.Binary)
                    {
                        throw new MultiplayerException(MultiplayerError.InvalidResponse, Localization.L.Multiplayer.InvalidResponse);
                    }

                    stream.Write(buffer, 0, result.Count);
                    if (result.EndOfMessage)
                    {
                        return new RtaWebSocketMessage { Text = Encoding.UTF8.GetString(stream.ToArray()) };
                    }
                }
            }
        }

        public async Task CloseAsync(CancellationToken cancellationToken)
        {
            if (_socket.State == WebSocketState.Open || _socket.State == WebSocketState.CloseReceived)
            {
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken).ConfigureAwait(false);
            }
        }

        public void Dispose()
        {
            _socket.Dispose();
        }
    }
}
