using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public interface IRtaDelay
    {
        Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
    }

    public sealed class RtaClient
    {
        public const string NonceUrl = "https://rta.xboxlive.com/nonce";
        public const string ConnectUrl = "wss://rta.xboxlive.com/connect?nonce=";
        public const string Subprotocol = "rta.xboxlive.com.V2";

        private readonly IMultiplayerHttpTransport _http;
        private readonly IRtaWebSocketFactory _sockets;
        private readonly XboxLiveCredential _credential;
        private readonly IRtaDelay _delay;
        private readonly RtaEventDeduplicator _deduplicator;

        public RtaClient(
            IMultiplayerHttpTransport http,
            IRtaWebSocketFactory sockets,
            XboxLiveCredential credential,
            IRtaDelay delay,
            RtaEventDeduplicator deduplicator)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (sockets == null)
            {
                throw new ArgumentNullException("sockets");
            }

            if (credential == null || string.IsNullOrWhiteSpace(credential.UserHash) || string.IsNullOrWhiteSpace(credential.XstsToken))
            {
                throw new MultiplayerException(MultiplayerError.AuthenticationRequired, L.Multiplayer.AuthenticationRequired);
            }

            _http = http;
            _sockets = sockets;
            _credential = credential;
            _delay = delay ?? new SystemRtaDelay();
            _deduplicator = deduplicator ?? new RtaEventDeduplicator(256);
        }

        public event Action<int> Connected;

        public event Action<int> Reconnecting;

        public async Task RunAsync(IList<string> resources, Func<RtaEvent, Task> onEvent, CancellationToken cancellationToken)
        {
            if (resources == null || resources.Count == 0 || onEvent == null)
            {
                throw new ArgumentException("RTA resources and event handler are required");
            }

            var unique = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < resources.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(resources[i]) || !unique.Add(resources[i]))
                {
                    throw new ArgumentException("RTA resources must be unique and nonempty");
                }
            }

            int generation = 0;
            int failures = 0;
            while (!cancellationToken.IsCancellationRequested)
            {
                IRtaWebSocket socket = null;
                try
                {
                    string nonce = await GetNonce(cancellationToken).ConfigureAwait(false);
                    socket = _sockets.Create();
                    await socket.ConnectAsync(new Uri(ConnectUrl + Uri.EscapeDataString(nonce)), Subprotocol, cancellationToken).ConfigureAwait(false);
                    var pending = new Dictionary<int, TaskCompletionSource<RtaMessage>>();
                    var sendGate = new SemaphoreSlim(1, 1);
                    var subscriptions = new Task[resources.Count];
                    for (int i = 0; i < resources.Count; i++)
                    {
                        subscriptions[i] = Subscribe(socket, pending, sendGate, i, resources[i], cancellationToken);
                    }

                    using (var receiveCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        Task receiving = ReceiveLoop(socket, pending, onEvent, receiveCancellation.Token);
                        try
                        {
                            await Task.WhenAll(subscriptions).ConfigureAwait(false);
                        }
                        catch
                        {
                            receiveCancellation.Cancel();
                            try
                            {
                                await receiving.ConfigureAwait(false);
                            }
                            catch
                            {
                            }

                            throw;
                        }

                        generation++;
                        failures = 0;
                        var connected = Connected;
                        if (connected != null)
                        {
                            try
                            {
                                connected(generation);
                            }
                            catch
                            {
                            }
                        }

                        await receiving.ConfigureAwait(false);
                        throw new MultiplayerException(MultiplayerError.TransportClosed, L.Multiplayer.TransportClosed);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    failures++;
                    var reconnecting = Reconnecting;
                    if (reconnecting != null)
                    {
                        try
                        {
                            reconnecting(failures);
                        }
                        catch
                        {
                        }
                    }

                    try
                    {
                        await _delay.DelayAsync(Backoff(failures), cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }
                }
                finally
                {
                    if (socket != null)
                    {
                        try
                        {
                            await socket.CloseAsync(CancellationToken.None).ConfigureAwait(false);
                        }
                        catch
                        {
                        }

                        var disposable = socket as IDisposable;
                        if (disposable != null)
                        {
                            disposable.Dispose();
                        }
                    }
                }
            }
        }

        private async Task<string> GetNonce(CancellationToken cancellationToken)
        {
            MultiplayerHttpResponse response;
            try
            {
                response = await _http.SendAsync(new MultiplayerHttpRequest
                {
                    Method = "GET",
                    Url = NonceUrl,
                    Headers = new Dictionary<string, string> { { "Authorization", _credential.Authorization() } },
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is InvalidOperationException)
            {
                throw new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed, ex);
            }

            if (response == null)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            if (response.StatusCode < 200 || response.StatusCode >= 300)
            {
                throw MultiplayerException.FromStatus(response.StatusCode);
            }

            try
            {
                JNode body = JNode.Parse(response.Body);
                string nonce = MultiplayerProtocol.RequiredString(body["nonce"]);
                return nonce;
            }
            catch (FormatException ex)
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse, ex);
            }
        }

        private async Task ReceiveLoop(
            IRtaWebSocket socket,
            Dictionary<int, TaskCompletionSource<RtaMessage>> pending,
            Func<RtaEvent, Task> onEvent,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                RtaWebSocketMessage frame = await socket.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (frame == null || frame.IsClose)
                {
                    throw new MultiplayerException(MultiplayerError.TransportClosed, L.Multiplayer.TransportClosed);
                }

                RtaMessage message = RtaCodec.Decode(frame.Text);
                if (message.Kind == RtaMessageKind.Subscribe || message.Kind == RtaMessageKind.Unsubscribe)
                {
                    TaskCompletionSource<RtaMessage> completion;
                    lock (pending)
                    {
                        if (!pending.TryGetValue(message.SequenceId, out completion))
                        {
                            continue;
                        }

                        pending.Remove(message.SequenceId);
                    }

                    if (message.Status == 0)
                    {
                        completion.TrySetResult(message);
                    }
                    else
                    {
                        completion.TrySetException(new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.SubscriptionRejected));
                    }
                }
                else if (message.Kind == RtaMessageKind.Event)
                {
                    var value = new RtaEvent { SubscriptionId = message.SubscriptionId, Data = message.Data };
                    if (_deduplicator.TryAccept(value))
                    {
                        await onEvent(value).ConfigureAwait(false);
                    }
                }
            }
        }

        private static async Task Subscribe(
            IRtaWebSocket socket,
            Dictionary<int, TaskCompletionSource<RtaMessage>> pending,
            SemaphoreSlim sendGate,
            int sequence,
            string resource,
            CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<RtaMessage>();
            lock (pending)
            {
                pending.Add(sequence, completion);
            }

            try
            {
                await sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await socket.SendAsync(RtaCodec.EncodeSubscribe(sequence, resource), cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    sendGate.Release();
                }

                Task timeout = Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
                Task finished = await Task.WhenAny(completion.Task, timeout).ConfigureAwait(false);
                if (finished != completion.Task)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.SubscriptionTimeout);
                }

                await completion.Task.ConfigureAwait(false);
            }
            catch
            {
                lock (pending)
                {
                    pending.Remove(sequence);
                }

                throw;
            }
        }

        private static TimeSpan Backoff(int failures)
        {
            int seconds = Math.Min(30, 1 << Math.Min(5, Math.Max(0, failures - 1)));
            return TimeSpan.FromSeconds(seconds);
        }

        private sealed class SystemRtaDelay : IRtaDelay
        {
            public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
            {
                return Task.Delay(delay, cancellationToken);
            }
        }
    }
}
