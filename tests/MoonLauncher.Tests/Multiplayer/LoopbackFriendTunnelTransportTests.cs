using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class LoopbackFriendTunnelTransportTests
    {
        [Fact]
        public async Task PairTransfersBytesInBothDirections()
        {
            var transport = new LoopbackFriendTunnelTransport();
            IFriendTunnelListener listener = await transport.ListenAsync("loopback://room/one", CancellationToken.None);
            Task<IFriendTunnelConnection> accepting = listener.AcceptAsync(CancellationToken.None);
            IFriendTunnelConnection client = await transport.ConnectAsync("loopback://room/one", CancellationToken.None);
            IFriendTunnelConnection server = await accepting;
            byte[] request = Encoding.UTF8.GetBytes("hello");

            await client.SendAsync(request, CancellationToken.None);
            request[0] = 0;
            byte[] received = await server.ReceiveAsync(CancellationToken.None);
            await server.SendAsync(Encoding.UTF8.GetBytes("world"), CancellationToken.None);

            Assert.Equal("hello", Encoding.UTF8.GetString(received));
            Assert.Equal("world", Encoding.UTF8.GetString(await client.ReceiveAsync(CancellationToken.None)));
            await server.CloseAsync(CancellationToken.None);
            Assert.Null(await client.ReceiveAsync(CancellationToken.None));
            Assert.False(client.IsOpen);
            await listener.CloseAsync(CancellationToken.None);
        }

        [Fact]
        public async Task UnknownAndDuplicateEndpointsFail()
        {
            var transport = new LoopbackFriendTunnelTransport();
            await Assert.ThrowsAsync<MultiplayerException>(
                () => transport.ConnectAsync("loopback://room/missing", CancellationToken.None));
            IFriendTunnelListener listener = await transport.ListenAsync("loopback://room/one", CancellationToken.None);

            await Assert.ThrowsAsync<MultiplayerException>(
                () => transport.ListenAsync("loopback://room/one", CancellationToken.None));
            await listener.CloseAsync(CancellationToken.None);
        }

        [Theory]
        [InlineData("https://room/one")]
        [InlineData("loopback:///missing-host")]
        [InlineData("loopback://room/one?secret=x")]
        public async Task InvalidEndpointsAreRejected(string endpoint)
        {
            var transport = new LoopbackFriendTunnelTransport();
            await Assert.ThrowsAsync<MultiplayerException>(
                () => transport.ListenAsync(endpoint, CancellationToken.None));
        }
    }
}
