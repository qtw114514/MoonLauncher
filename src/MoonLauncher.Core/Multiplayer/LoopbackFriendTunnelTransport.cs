using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class LoopbackFriendTunnelTransport : IFriendTunnelTransport
    {
        private const int MaxPayloadBytes = 1024 * 1024;
        private readonly object _gate = new object();
        private readonly Dictionary<string, LoopbackListener> _listeners = new Dictionary<string, LoopbackListener>(StringComparer.Ordinal);

        public Task<IFriendTunnelListener> ListenAsync(string endpoint, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateEndpoint(endpoint);
            var listener = new LoopbackListener(this, endpoint);
            lock (_gate)
            {
                if (_listeners.ContainsKey(endpoint))
                {
                    throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.TunnelUnavailable);
                }

                _listeners.Add(endpoint, listener);
            }

            return Task.FromResult<IFriendTunnelListener>(listener);
        }

        public Task<IFriendTunnelConnection> ConnectAsync(string endpoint, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateEndpoint(endpoint);
            LoopbackListener listener;
            lock (_gate)
            {
                if (!_listeners.TryGetValue(endpoint, out listener) || listener.IsClosed)
                {
                    throw new MultiplayerException(MultiplayerError.NotFound, L.Multiplayer.RoomNotFound);
                }
            }

            var clientInbox = new Inbox();
            var serverInbox = new Inbox();
            var client = new LoopbackConnection(clientInbox, serverInbox);
            var server = new LoopbackConnection(serverInbox, clientInbox);
            listener.Enqueue(server);
            return Task.FromResult<IFriendTunnelConnection>(client);
        }

        private static void ValidateEndpoint(string endpoint)
        {
            Uri uri;
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out uri) || uri.Scheme != "loopback" ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidTunnelEndpoint);
            }
        }

        private sealed class LoopbackListener : IFriendTunnelListener
        {
            private readonly LoopbackFriendTunnelTransport _owner;
            private readonly Inbox _pending = new Inbox();

            internal LoopbackListener(LoopbackFriendTunnelTransport owner, string endpoint)
            {
                _owner = owner;
                Endpoint = endpoint;
            }

            public string Endpoint { get; private set; }

            internal bool IsClosed
            {
                get { return _pending.Closed; }
            }

            public async Task<IFriendTunnelConnection> AcceptAsync(CancellationToken cancellationToken)
            {
                object item = await _pending.Receive(cancellationToken).ConfigureAwait(false);
                if (item == null)
                {
                    throw new MultiplayerException(MultiplayerError.TransportClosed, L.Multiplayer.TransportClosed);
                }

                return (IFriendTunnelConnection)item;
            }

            public Task CloseAsync(CancellationToken cancellationToken)
            {
                lock (_owner._gate)
                {
                    _owner._listeners.Remove(Endpoint);
                }

                _pending.Close();
                return Task.CompletedTask;
            }

            internal void Enqueue(IFriendTunnelConnection connection)
            {
                if (!_pending.TryEnqueue(connection))
                {
                    throw new MultiplayerException(MultiplayerError.TransportClosed, L.Multiplayer.TransportClosed);
                }
            }
        }

        private sealed class LoopbackConnection : IFriendTunnelConnection
        {
            private readonly Inbox _incoming;
            private readonly Inbox _outgoing;

            internal LoopbackConnection(Inbox incoming, Inbox outgoing)
            {
                _incoming = incoming;
                _outgoing = outgoing;
            }

            public bool IsOpen
            {
                get { return !_incoming.Closed && !_outgoing.Closed; }
            }

            public Task SendAsync(byte[] payload, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (payload == null)
                {
                    throw new ArgumentNullException("payload");
                }

                if (payload.Length > MaxPayloadBytes)
                {
                    throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.PayloadTooLarge);
                }

                if (_incoming.Closed || !_outgoing.TryEnqueue((byte[])payload.Clone()))
                {
                    throw new MultiplayerException(MultiplayerError.TransportClosed, L.Multiplayer.TransportClosed);
                }

                return Task.CompletedTask;
            }

            public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken)
            {
                object value = await _incoming.Receive(cancellationToken).ConfigureAwait(false);
                return (byte[])value;
            }

            public Task CloseAsync(CancellationToken cancellationToken)
            {
                _incoming.Close();
                _outgoing.Close();
                return Task.CompletedTask;
            }
        }

        private sealed class Inbox
        {
            private readonly object _gate = new object();
            private readonly Queue<object> _items = new Queue<object>();
            private readonly SemaphoreSlim _available = new SemaphoreSlim(0);
            private bool _closed;

            internal bool Closed
            {
                get
                {
                    lock (_gate)
                    {
                        return _closed;
                    }
                }
            }

            internal bool TryEnqueue(object value)
            {
                lock (_gate)
                {
                    if (_closed)
                    {
                        return false;
                    }

                    _items.Enqueue(value);
                }

                _available.Release();
                return true;
            }

            internal async Task<object> Receive(CancellationToken cancellationToken)
            {
                while (true)
                {
                    await _available.WaitAsync(cancellationToken).ConfigureAwait(false);
                    lock (_gate)
                    {
                        if (_items.Count > 0)
                        {
                            return _items.Dequeue();
                        }

                        if (_closed)
                        {
                            return null;
                        }
                    }
                }
            }

            internal void Close()
            {
                lock (_gate)
                {
                    if (_closed)
                    {
                        return;
                    }

                    _closed = true;
                }

                _available.Release();
            }
        }
    }
}
