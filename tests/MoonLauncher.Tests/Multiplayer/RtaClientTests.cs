using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class RtaClientTests
    {
        [Fact]
        public async Task ReconnectsResubscribesAndSuppressesReplayedEvents()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(200, "{\"nonce\":\"first\"}");
            http.Enqueue(200, "{\"nonce\":\"second\"}");
            var first = new FakeSocket(
                "[1,0,0,\"sub\",{}]",
                "[3,\"sub\",{\"value\":1}]",
                "[3,\"sub\",{\"value\":1}]");
            first.EnqueueClose();
            var second = new FakeSocket(
                "[1,0,0,\"sub\",{}]",
                "[3,\"sub\",{\"value\":1}]",
                "[3,\"sub\",{\"value\":2}]");
            var factory = new FakeSocketFactory(first, second);
            var delay = new ImmediateDelay();
            var client = new RtaClient(http, factory, Credential(), delay, new RtaEventDeduplicator(16));
            var cancellation = new CancellationTokenSource();
            int connected = 0;
            int reconnecting = 0;
            int events = 0;
            client.Connected += _ => connected++;
            client.Reconnecting += _ => reconnecting++;

            await client.RunAsync(new List<string> { "https://sessiondirectory.xboxlive.com/connections/" }, value =>
            {
                events++;
                if (value.Data["value"].AsNumber() == 2)
                {
                    cancellation.Cancel();
                }

                return Task.CompletedTask;
            }, cancellation.Token);

            Assert.Equal(2, connected);
            Assert.Equal(1, reconnecting);
            Assert.Equal(2, events);
            Assert.Equal(2, factory.Created);
            Assert.Single(first.Sent);
            Assert.Single(second.Sent);
            Assert.Equal(first.Sent[0], second.Sent[0]);
            Assert.Equal(1, delay.Calls);
        }

        [Fact]
        public async Task CancelStopsWithoutReconnect()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(200, "{\"nonce\":\"first\"}");
            var socket = new FakeSocket("[1,0,0,\"sub\",{}]");
            var factory = new FakeSocketFactory(socket);
            var delay = new ImmediateDelay();
            var client = new RtaClient(http, factory, Credential(), delay, new RtaEventDeduplicator(16));
            var cancellation = new CancellationTokenSource();
            client.Connected += _ => cancellation.Cancel();

            await client.RunAsync(new List<string> { "resource" }, _ => Task.CompletedTask, cancellation.Token);

            Assert.Equal(1, factory.Created);
            Assert.Equal(0, delay.Calls);
        }

        private static XboxLiveCredential Credential()
        {
            return new XboxLiveCredential { Xuid = "1234", UserHash = "uhs", XstsToken = "token" };
        }

        private sealed class ImmediateDelay : IRtaDelay
        {
            public int Calls { get; private set; }

            public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
            {
                Calls++;
                cancellationToken.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }
        }

        private sealed class FakeSocketFactory : IRtaWebSocketFactory
        {
            private readonly Queue<FakeSocket> _sockets;

            internal FakeSocketFactory(params FakeSocket[] sockets)
            {
                _sockets = new Queue<FakeSocket>(sockets);
            }

            public int Created { get; private set; }

            public IRtaWebSocket Create()
            {
                Created++;
                if (_sockets.Count == 0)
                {
                    throw new InvalidOperationException("no fake socket");
                }

                return _sockets.Dequeue();
            }
        }

        private sealed class FakeSocket : IRtaWebSocket
        {
            private readonly Queue<RtaWebSocketMessage> _messages = new Queue<RtaWebSocketMessage>();
            private readonly TaskCompletionSource<bool> _closed = new TaskCompletionSource<bool>();

            internal FakeSocket(params string[] messages)
            {
                foreach (string message in messages)
                {
                    _messages.Enqueue(new RtaWebSocketMessage { Text = message });
                }
            }

            public List<string> Sent { get; } = new List<string>();

            public Task ConnectAsync(Uri uri, string subprotocol, CancellationToken cancellationToken)
            {
                Assert.Equal(RtaClient.Subprotocol, subprotocol);
                return Task.CompletedTask;
            }

            public Task SendAsync(string text, CancellationToken cancellationToken)
            {
                Sent.Add(text);
                return Task.CompletedTask;
            }

            public async Task<RtaWebSocketMessage> ReceiveAsync(CancellationToken cancellationToken)
            {
                while (true)
                {
                    if (_messages.Count > 0)
                    {
                        return _messages.Dequeue();
                    }

                    Task canceled = Task.Delay(-1, cancellationToken);
                    await Task.WhenAny(_closed.Task, canceled);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_closed.Task.IsCompleted)
                    {
                        return new RtaWebSocketMessage { IsClose = true };
                    }
                }
            }

            public Task CloseAsync(CancellationToken cancellationToken)
            {
                _closed.TrySetResult(true);
                return Task.CompletedTask;
            }

            internal void EnqueueClose()
            {
                _messages.Enqueue(new RtaWebSocketMessage { IsClose = true });
            }
        }
    }
}
