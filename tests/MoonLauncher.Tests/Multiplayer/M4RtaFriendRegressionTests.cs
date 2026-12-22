using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class M4RtaFriendRegressionTests : IDisposable
    {
        private readonly string _directory;
        private readonly string _filePath;

        public M4RtaFriendRegressionTests()
        {
            _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            _filePath = Path.Combine(_directory, "friends.json");
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, true);
                }
            }
            catch
            {
            }
        }

        [Fact]
        public void FailedSaveRollsBackMemoryAndKeepsDiskData()
        {
            var store = new FriendStore(_filePath);
            store.Add("Alex", "123");
            string originalContent = File.ReadAllText(_filePath);

            using (var locked = new FileStream(_filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                store.Add("Bo", "456");
                Assert.True(store.Remove("123", null));
            }

            Assert.False(File.Exists(_filePath + ".tmp"));
            Assert.Equal(originalContent, File.ReadAllText(_filePath));
            IList<Friend> memory = store.Load();
            Assert.Single(memory);
            Assert.Equal("Alex", memory[0].Gamertag);
            IList<Friend> disk = new FriendStore(_filePath).Load();
            Assert.Single(disk);
            Assert.Equal("Alex", disk[0].Gamertag);
        }

        [Fact]
        public async Task CancelDuringBackoffCompletesWithoutThrowing()
        {
            var http = new M4Http();
            http.Enqueue(200, "{\"nonce\":\"first\"}");
            var socket = new M4Socket("[1,0,0,\"sub\",{}]");
            socket.EnqueueClose();
            var factory = new M4SocketFactory(socket);
            var cancellation = new CancellationTokenSource();
            var delay = new M4BackoffCancelDelay(cancellation);
            var client = new RtaClient(http, factory, Credential(), delay, new RtaEventDeduplicator(16));
            int reconnecting = 0;
            client.Reconnecting += _ => reconnecting++;

            await client.RunAsync(new List<string> { "resource" }, _ => Task.CompletedTask, cancellation.Token);

            Assert.True(cancellation.IsCancellationRequested);
            Assert.Equal(1, delay.Calls);
            Assert.Equal(1, reconnecting);
            Assert.Equal(1, factory.Created);
        }

        [Fact]
        public async Task ThrowingConnectedHandlerDoesNotTriggerReconnect()
        {
            var http = new M4Http();
            http.Enqueue(200, "{\"nonce\":\"first\"}");
            http.Enqueue(200, "{\"nonce\":\"second\"}");
            var first = new M4Socket("[1,0,0,\"sub\",{}]");
            var second = new M4Socket("[1,0,0,\"sub\",{}]");
            var factory = new M4SocketFactory(first, second);
            var delay = new M4ImmediateDelay();
            var client = new RtaClient(http, factory, Credential(), delay, new RtaEventDeduplicator(16));
            var cancellation = new CancellationTokenSource();
            var connectedCalled = new TaskCompletionSource<bool>();
            int reconnecting = 0;
            client.Reconnecting += _ => reconnecting++;
            client.Connected += generation =>
            {
                if (generation == 1)
                {
                    connectedCalled.TrySetResult(true);
                    throw new InvalidOperationException("subscriber failure");
                }

                cancellation.Cancel();
            };

            Task running = client.RunAsync(new List<string> { "resource" }, _ => Task.CompletedTask, cancellation.Token);
            await connectedCalled.Task;
            await Task.Delay(100);
            Assert.Equal(0, reconnecting);
            Assert.Equal(1, factory.Created);
            Assert.False(running.IsCompleted);

            first.SimulateServerClose();
            await running;

            Assert.Equal(2, factory.Created);
            Assert.Equal(1, reconnecting);
        }

        private static XboxLiveCredential Credential()
        {
            return new XboxLiveCredential { Xuid = "1234", UserHash = "uhs", XstsToken = "token" };
        }

        private sealed class M4Http : IMultiplayerHttpTransport
        {
            private readonly Queue<MultiplayerHttpResponse> _responses = new Queue<MultiplayerHttpResponse>();

            public void Enqueue(int status, string body)
            {
                _responses.Enqueue(new MultiplayerHttpResponse { StatusCode = status, Body = body });
            }

            public Task<MultiplayerHttpResponse> SendAsync(MultiplayerHttpRequest request, CancellationToken cancellationToken)
            {
                return Task.FromResult(_responses.Dequeue());
            }
        }

        private sealed class M4BackoffCancelDelay : IRtaDelay
        {
            private readonly CancellationTokenSource _cancellation;

            public M4BackoffCancelDelay(CancellationTokenSource cancellation)
            {
                _cancellation = cancellation;
            }

            public int Calls { get; private set; }

            public async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
            {
                Calls++;
                _cancellation.Cancel();
                await Task.Delay(delay, cancellationToken);
            }
        }

        private sealed class M4ImmediateDelay : IRtaDelay
        {
            public int Calls { get; private set; }

            public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
            {
                Calls++;
                return Task.CompletedTask;
            }
        }

        private sealed class M4SocketFactory : IRtaWebSocketFactory
        {
            private readonly Queue<M4Socket> _sockets;

            public M4SocketFactory(params M4Socket[] sockets)
            {
                _sockets = new Queue<M4Socket>(sockets);
            }

            public int Created { get; private set; }

            public IRtaWebSocket Create()
            {
                Created++;
                return _sockets.Dequeue();
            }
        }

        private sealed class M4Socket : IRtaWebSocket
        {
            private readonly Queue<RtaWebSocketMessage> _messages = new Queue<RtaWebSocketMessage>();
            private readonly TaskCompletionSource<bool> _closed = new TaskCompletionSource<bool>();

            public M4Socket(params string[] messages)
            {
                foreach (string message in messages)
                {
                    _messages.Enqueue(new RtaWebSocketMessage { Text = message });
                }
            }

            public Task ConnectAsync(Uri uri, string subprotocol, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task SendAsync(string text, CancellationToken cancellationToken)
            {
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

            public void EnqueueClose()
            {
                _messages.Enqueue(new RtaWebSocketMessage { IsClose = true });
            }

            public void SimulateServerClose()
            {
                _closed.TrySetResult(true);
            }
        }
    }
}
