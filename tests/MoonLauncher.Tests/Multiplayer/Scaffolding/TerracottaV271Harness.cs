using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public sealed class TerracottaV271Harness
    {
        [Fact(Skip = "Manual live interoperability test; configure ML_INTEROP_* and remove Skip to run.")]
        public async Task JoinTerracottaWithEasyTier271()
        {
            string root = Environment.GetEnvironmentVariable("ML_INTEROP_ROOT");
            string room = Environment.GetEnvironmentVariable("ML_INTEROP_ROOM");
            string easyTierDirectory = Environment.GetEnvironmentVariable("ML_INTEROP_EASYTIER");
            Assert.False(string.IsNullOrWhiteSpace(root));
            Assert.False(string.IsNullOrWhiteSpace(room));
            Assert.False(string.IsNullOrWhiteSpace(easyTierDirectory));
            MoonLauncher.Core.Logging.Log.UseFile(Path.Combine(root, "v271-live.log"));
            var runtime = new EasyTierProcessRuntime(null, null, easyTierDirectory);
            var options = new ScaffoldingP2pOptions
            {
                PreferredScaffoldingPort = 0,
                ScanPollMilliseconds = 100,
                HostKeepaliveMilliseconds = 1000,
                GuestTimeoutMilliseconds = 15000,
                PeerDiscoveryAttempts = 40,
                PeerDiscoveryIntervalMilliseconds = 500,
                PingVerificationAttempts = 60,
                PingVerificationIntervalMilliseconds = 500,
                GuestHeartbeatMilliseconds = 1000,
                ClientTimeoutMilliseconds = 3000,
                AdvertiseClientManifest = false,
            };
            using (var service = new ScaffoldingP2pService(
                runtime,
                new FakeLanBridge(),
                new ScaffoldingIdentityStore(Path.Combine(root, "identity")),
                Path.Combine(root, "received"),
                "MoonLauncher v2.7.1 Test",
                options))
            {
                try
                {
                    await service.JoinRoomAsync(room, "MoonGuest271", null, CancellationToken.None);
                    ScaffoldingStateSnapshot ready = await WaitForStateAsync(
                        service,
                        state => state.State == ScaffoldingSessionState.GuestOk && state.Profiles.Any(profile => profile.Kind == "HOST"),
                        60000);
                    Assert.Contains(ready.Profiles, profile => profile.Kind == "HOST");

                    int separator = ready.DirectConnectAddress.LastIndexOf(':');
                    int port = separator < 0 ? 25565 : int.Parse(ready.DirectConnectAddress.Substring(separator + 1));
                    using (var client = new TcpClient())
                    {
                        Task connect = client.ConnectAsync(IPAddress.Loopback, port);
                        Assert.True(await Task.WhenAny(connect, Task.Delay(5000)) == connect);
                        NetworkStream stream = client.GetStream();
                        await stream.WriteAsync(new byte[] { 0xFE }, 0, 1);
                        var response = new byte[1];
                        Task<int> read = stream.ReadAsync(response, 0, 1);
                        Assert.True(await Task.WhenAny(read, Task.Delay(5000)) == read);
                        Assert.Equal(0xFF, response[0]);
                    }

                    await AssertConnectedForAsync(service, TimeSpan.FromSeconds(45));
                    File.WriteAllText(Path.Combine(root, "guest-done"), "ok");
                }
                finally
                {
                    await service.CloseRoomAsync(CancellationToken.None);
                }
            }
        }

        private static async Task AssertConnectedForAsync(IScaffoldingP2pService service, TimeSpan duration)
        {
            DateTime deadline = DateTime.UtcNow + duration;
            while (DateTime.UtcNow < deadline)
            {
                ScaffoldingStateSnapshot state = service.CurrentState;
                Assert.True(
                    state.State == ScaffoldingSessionState.GuestOk,
                    "Disconnected: state=" + state.State + ", failure=" + state.FailureKind);
                Assert.Contains(state.Profiles, profile => profile.Kind == "HOST");
                await Task.Delay(250);
            }
        }

        private static async Task<ScaffoldingStateSnapshot> WaitForStateAsync(
            IScaffoldingP2pService service,
            Func<ScaffoldingStateSnapshot, bool> predicate,
            int timeoutMs)
        {
            var completion = new TaskCompletionSource<ScaffoldingStateSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<ScaffoldingStateSnapshot> handler = snapshot =>
            {
                if (snapshot.State == ScaffoldingSessionState.Exception)
                {
                    completion.TrySetException(new InvalidOperationException("Guest failed: " + snapshot.FailureKind));
                }
                else if (predicate(snapshot))
                {
                    completion.TrySetResult(snapshot);
                }
            };
            service.StateChanged += handler;
            try
            {
                if (predicate(service.CurrentState)) return service.CurrentState;
                Task completed = await Task.WhenAny(completion.Task, Task.Delay(timeoutMs));
                Assert.True(completed == completion.Task, "Timed out; state=" + service.CurrentState.State + ", failure=" + service.CurrentState.FailureKind);
                return await completion.Task;
            }
            finally
            {
                service.StateChanged -= handler;
            }
        }

        private sealed class FakeLanBridge : IMinecraftLanBridgeFactory
        {
            public IMinecraftLanScanner CreateScanner(string excludedMotd) { throw new NotSupportedException(); }
            public IMinecraftLanBroadcaster CreateBroadcaster(int port, string motd) { return new FakeBroadcaster(port); }
            public IMinecraftServerProbe CreateProbe() { return new FakeProbe(); }
        }

        private sealed class FakeBroadcaster : IMinecraftLanBroadcaster
        {
            public FakeBroadcaster(int port) { Port = port; }
            public int Port { get; private set; }
            public void Dispose() { }
        }

        private sealed class FakeProbe : IMinecraftServerProbe
        {
            public Task<bool> IsReachableAsync(int port, CancellationToken cancellationToken) { return Task.FromResult(true); }
        }
    }
}
