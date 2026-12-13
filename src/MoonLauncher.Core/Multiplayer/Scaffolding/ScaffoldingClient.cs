using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    internal sealed class ScaffoldingClient : IDisposable
    {
        private const int DefaultTimeoutMilliseconds = 64000;

        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly int _timeoutMilliseconds;
        private volatile bool _alive = true;
        private bool _disposed;

        private ScaffoldingClient(TcpClient client, int timeoutMilliseconds)
        {
            _client = client;
            _stream = client.GetStream();
            _timeoutMilliseconds = timeoutMilliseconds;
        }

        public bool IsAlive
        {
            get { return _alive && !_disposed; }
        }

        public static async Task<ScaffoldingClient> ConnectAsync(
            IPAddress address,
            int port,
            CancellationToken cancellationToken,
            int timeoutMilliseconds = DefaultTimeoutMilliseconds)
        {
            var client = new TcpClient(address.AddressFamily);
            client.NoDelay = true;
            client.ReceiveTimeout = timeoutMilliseconds;
            client.SendTimeout = timeoutMilliseconds;
            try
            {
                using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeoutCts.CancelAfter(timeoutMilliseconds);
                    Task connectTask = client.ConnectAsync(address, port);
                    Task completed = await Task.WhenAny(connectTask, Task.Delay(Timeout.Infinite, timeoutCts.Token)).ConfigureAwait(false);
                    if (completed != connectTask)
                    {
                        client.Dispose();
                        cancellationToken.ThrowIfCancellationRequested();
                        throw new TimeoutException("Scaffolding connection timed out.");
                    }

                    await connectTask.ConfigureAwait(false);
                }

                return new ScaffoldingClient(client, timeoutMilliseconds);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        public async Task<byte[]> SendAsync(string ns, string path, byte[] body, CancellationToken cancellationToken)
        {
            ScaffoldingPacketResponse response = await SendRawAsync(ns, path, body, cancellationToken).ConfigureAwait(false);
            if (response == null || !response.IsOk)
            {
                return null;
            }

            return response.Data;
        }

        public async Task<ScaffoldingPacketResponse> SendRawAsync(string ns, string path, byte[] body, CancellationToken cancellationToken)
        {
            if (!IsAlive)
            {
                return null;
            }

            byte[] frame = ScaffoldingFrameCodec.EncodeRequest(ns, path, body);
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!IsAlive)
                {
                    return null;
                }

                using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeoutCts.CancelAfter(_timeoutMilliseconds);
                    using (timeoutCts.Token.Register(CloseTransport))
                    {
                        await _stream.WriteAsync(frame, 0, frame.Length, timeoutCts.Token).ConfigureAwait(false);
                        await _stream.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
                        return await ScaffoldingFrameCodec.ReadResponseAsync(_stream, timeoutCts.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _alive = false;
                throw;
            }
            catch (Exception ex) when (ex is IOException || ex is SocketException || ex is ObjectDisposedException || ex is OperationCanceledException)
            {
                _alive = false;
                CloseTransport();
                return null;
            }
            finally
            {
                _gate.Release();
            }
        }

        private void CloseTransport()
        {
            _alive = false;
            try
            {
                _client.Close();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseTransport();
            _stream.Dispose();
            _client.Dispose();
            _gate.Dispose();
        }
    }
}
