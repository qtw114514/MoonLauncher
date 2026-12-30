using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public delegate Task<ScaffoldingPacketResponse> ScaffoldingHandler(byte[] requestBody, CancellationToken cancellationToken);

    internal sealed class ScaffoldingServer : IDisposable
    {
        public const int DefaultPort = 13448;
        private const int ConnectionTimeoutMilliseconds = 64000;
        private const int MaxConcurrentClients = 64;

        private readonly Dictionary<string, ScaffoldingHandler> _handlers = new Dictionary<string, ScaffoldingHandler>(StringComparer.Ordinal);
        private readonly List<string> _protocolNames = new List<string>();
        private readonly SemaphoreSlim _clientSlots = new SemaphoreSlim(MaxConcurrentClients, MaxConcurrentClients);
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        private readonly object _clientsGate = new object();
        private readonly HashSet<TcpClient> _activeClients = new HashSet<TcpClient>();
        private readonly Task _acceptLoop;
        private bool _disposed;

        internal int IdleTimeoutMilliseconds { get; set; }

        public ScaffoldingServer(IEnumerable<KeyValuePair<string, ScaffoldingHandler>> handlers, int preferredPort)
        {
            if (handlers == null)
            {
                throw new ArgumentNullException("handlers");
            }

            foreach (KeyValuePair<string, ScaffoldingHandler> entry in handlers)
            {
                string[] parts = (entry.Key ?? string.Empty).Split(':');
                if (parts.Length != 2
                    || !ScaffoldingFrameCodec.IsValidIdentifier(parts[0])
                    || !ScaffoldingFrameCodec.IsValidIdentifier(parts[1]))
                {
                    throw new ArgumentException("Invalid handler protocol name: " + entry.Key);
                }

                if (!_handlers.ContainsKey(entry.Key))
                {
                    _protocolNames.Add(entry.Key);
                }

                _handlers[entry.Key] = entry.Value;
            }

            if (!_handlers.ContainsKey("c:protocols"))
            {
                _protocolNames.Add("c:protocols");
                _handlers["c:protocols"] = HandleProtocolsAsync;
            }

            IdleTimeoutMilliseconds = ConnectionTimeoutMilliseconds;
            _listener = BindListener(preferredPort);
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _acceptLoop = Task.Run(() => AcceptLoopAsync(_shutdown.Token));
        }

        public int Port { get; private set; }

        public IList<string> ProtocolNames
        {
            get { return _protocolNames.AsReadOnly(); }
        }

        private Task<ScaffoldingPacketResponse> HandleProtocolsAsync(byte[] requestBody, CancellationToken cancellationToken)
        {
            string joined = string.Join("\0", _protocolNames.ToArray());
            return Task.FromResult(ScaffoldingPacketResponse.Ok(Encoding.ASCII.GetBytes(joined)));
        }

        private static TcpListener BindListener(int preferredPort)
        {
            if (preferredPort > 0)
            {
                try
                {
                    var preferred = new TcpListener(IPAddress.Loopback, preferredPort);
                    preferred.Start(128);
                    return preferred;
                }
                catch (SocketException)
                {
                }
            }

            var dynamicListener = new TcpListener(IPAddress.Loopback, 0);
            dynamicListener.Start(128);
            return dynamicListener;
        }

        private async Task AcceptLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    continue;
                }

                if (!_clientSlots.Wait(0))
                {
                    client.Dispose();
                    continue;
                }

                lock (_clientsGate)
                {
                    _activeClients.Add(client);
                }

                Task ignored = Task.Run(() => HandleClientWithReleaseAsync(client, cancellationToken));
            }
        }

        private async Task HandleClientWithReleaseAsync(TcpClient client, CancellationToken cancellationToken)
        {
            try
            {
                await HandleClientAsync(client, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
            finally
            {
                lock (_clientsGate)
                {
                    _activeClients.Remove(client);
                }

                client.Dispose();
                _clientSlots.Release();
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
        {
            using (client)
            using (NetworkStream stream = client.GetStream())
            {
                client.NoDelay = true;
                client.SendTimeout = ConnectionTimeoutMilliseconds;
                while (!cancellationToken.IsCancellationRequested)
                {
                    ScaffoldingRequestFrame request;
                    try
                    {
                        using (var idleCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                        {
                            idleCts.CancelAfter(IdleTimeoutMilliseconds);
                            try
                            {
                                request = await ScaffoldingFrameCodec.ReadRequestAsync(stream, idleCts.Token).ConfigureAwait(false);
                            }
                            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                            {
                                client.Close();
                                return;
                            }
                        }
                    }
                    catch (ScaffoldingFrameTooLargeException)
                    {
                        byte[] errorFrame = ScaffoldingFrameCodec.EncodeResponse(
                            ScaffoldingPacketResponse.FailText(
                                ScaffoldingFrameCodec.StatusPayloadTooLarge,
                                "Request body is too large."));
                        try
                        {
                            await stream.WriteAsync(errorFrame, 0, errorFrame.Length, cancellationToken).ConfigureAwait(false);
                            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                        }
                        catch (IOException)
                        {
                        }

                        return;
                    }
                    catch (InvalidDataException)
                    {
                        return;
                    }
                    catch (IOException)
                    {
                        return;
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                    if (request == null)
                    {
                        return;
                    }

                    string key = request.Namespace + ":" + request.Path;
                    ScaffoldingPacketResponse response;
                    ScaffoldingHandler handler;
                    if (_handlers.TryGetValue(key, out handler))
                    {
                        try
                        {
                            response = await handler(request.Body, cancellationToken).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            Log.Warn("scaffolding handler failed for " + key + ": " + ex.Message);
                            response = ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, ex.Message);
                        }
                    }
                    else
                    {
                        response = ScaffoldingPacketResponse.FailText(
                            ScaffoldingFrameCodec.StatusUnknownError,
                            "Requested protocol hasn't been implemented.");
                    }

                    try
                    {
                        byte[] frame = ScaffoldingFrameCodec.EncodeResponse(response);
                        await stream.WriteAsync(frame, 0, frame.Length, cancellationToken).ConfigureAwait(false);
                        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (InvalidDataException)
                    {
                        return;
                    }
                    catch (IOException)
                    {
                        return;
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _shutdown.Cancel();
            TcpClient[] clients;
            lock (_clientsGate)
            {
                clients = new List<TcpClient>(_activeClients).ToArray();
            }

            foreach (TcpClient client in clients)
            {
                try
                {
                    client.Close();
                }
                catch (Exception)
                {
                }
            }

            try
            {
                _listener.Stop();
            }
            catch (SocketException)
            {
            }

            try
            {
                _acceptLoop.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
            }

            _shutdown.Dispose();
        }
    }
}
