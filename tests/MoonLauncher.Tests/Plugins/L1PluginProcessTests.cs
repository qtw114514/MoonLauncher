using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class L1PluginProcessTests : IClassFixture<PluginIntegrationFixture>
    {
        private readonly PluginIntegrationFixture _fixture;

        public L1PluginProcessTests(PluginIntegrationFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task RealHostLoadsAndInvokesDespitePluginConsoleOutput()
        {
            var trust = new L1TrustPolicy();
            using (L1PluginProcess plugin = _fixture.CreateProcess(trust))
            {
                await plugin.StartAsync(CancellationToken.None);
                string answer = await plugin.InvokeAsync("answer", "null", CancellationToken.None);
                string echo = await plugin.InvokeAsync("echo", "{\"text\":\"hello\"}", CancellationToken.None);
                string context = await plugin.InvokeAsync("context", "null", CancellationToken.None);

                Assert.Equal("{\"value\":42}", answer);
                Assert.Equal("{\"text\":\"hello\"}", echo);
                Assert.Equal("{\"id\":\"fixture\"}", context);
            }
        }

        [Fact]
        public async Task CrashPropagatesAndAnotherPluginProcessStillWorks()
        {
            var trust = new L1TrustPolicy();
            using (L1PluginProcess crashed = _fixture.CreateProcess(trust))
            {
                await crashed.StartAsync(CancellationToken.None);
                PluginProcessCrashedException error = await Assert.ThrowsAsync<PluginProcessCrashedException>(() =>
                    crashed.InvokeAsync("crash", "null", CancellationToken.None));
                Assert.True(error.ExitCode == 23, error.Message);
                await Assert.ThrowsAsync<PluginProcessCrashedException>(() =>
                    crashed.InvokeAsync("answer", "null", CancellationToken.None));
            }

            using (L1PluginProcess independent = _fixture.CreateProcess(trust))
            {
                await independent.StartAsync(CancellationToken.None);
                Assert.Equal("{\"value\":42}", await independent.InvokeAsync("answer", "null", CancellationToken.None));
            }
        }

        [Fact]
        public async Task TimeoutStopsThePluginProcess()
        {
            var trust = new L1TrustPolicy();
            var options = new PluginHostOptions(_fixture.HostPath) { InvokeTimeout = TimeSpan.FromMilliseconds(200) };
            using (L1PluginProcess plugin = _fixture.CreateProcess(trust, options))
            {
                await plugin.StartAsync(CancellationToken.None);
                await Assert.ThrowsAsync<PluginTimeoutException>(() =>
                    plugin.InvokeAsync("delay", "null", CancellationToken.None));
                Assert.False(plugin.IsRunning);
            }
        }

        [Fact]
        public async Task OversizedResponseFailsTheProtocol()
        {
            var trust = new L1TrustPolicy();
            var options = new PluginHostOptions(_fixture.HostPath) { MaximumFrameBytes = 4096 };
            using (L1PluginProcess plugin = _fixture.CreateProcess(trust, options))
            {
                await plugin.StartAsync(CancellationToken.None);
                await Assert.ThrowsAsync<PluginProtocolException>(() =>
                    plugin.InvokeAsync("large", "null", CancellationToken.None));
                Assert.False(plugin.IsRunning);
            }
        }

        [Fact]
        public async Task ProtocolMismatchIsRejectedBeforePluginLoad()
        {
            var trust = new L1TrustPolicy();
            var options = new PluginHostOptions(_fixture.HostPath) { ProtocolVersion = 2 };
            using (L1PluginProcess plugin = _fixture.CreateProcess(trust, options))
            {
                PluginProtocolException error = await Assert.ThrowsAsync<PluginProtocolException>(() => plugin.StartAsync(CancellationToken.None));
                Assert.Contains("upgrade", error.Message);
            }
        }

        [Fact]
        public async Task ManagerRejectsUnsignedPluginBeforeStartingHost()
        {
            var trust = new L1TrustPolicy();
            PluginHostOptions options;
            using (PluginManager manager = _fixture.CreateManager(trust, out options))
            {
                string path = _fixture.WriteManifest(_fixture.Manifest());
                await Assert.ThrowsAsync<PluginTrustException>(() => manager.LoadAsync(path, true, CancellationToken.None));
                Assert.Equal(0, manager.ActiveCount);
            }
        }

        [Fact]
        public async Task ManagerStartsOnDemandAndUnloadTerminatesPlugin()
        {
            var trust = new L1TrustPolicy();
            PluginHostOptions options;
            using (PluginManager manager = _fixture.CreateManager(trust, out options))
            {
                Assert.Equal(0, manager.ActiveCount);
                L1PluginManifest manifest = _fixture.Manifest();
                trust.ConfirmUnsignedRisk(manifest);
                string path = _fixture.WriteManifest(manifest);
                await manager.LoadAsync(path, true, CancellationToken.None);
                Assert.Equal(1, manager.ActiveCount);
                Assert.Equal("{\"value\":42}", await manager.InvokeAsync("fixture", "answer", "null", CancellationToken.None));
                await manager.UnloadAsync("fixture", CancellationToken.None);
                Assert.Equal(0, manager.ActiveCount);
            }
        }
    }
}
