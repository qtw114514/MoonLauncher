using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class MinecraftLanBridgeTests
    {
        [Fact]
        public void AnnouncementFormatsAndParsesValidPackets()
        {
            string formatted = MinecraftLanAnnouncement.Format("Test World", 25565);
            string motd;
            int port;

            Assert.True(MinecraftLanAnnouncement.TryParse(formatted, out motd, out port));
            Assert.Equal("Test World", motd);
            Assert.Equal(25565, port);
        }

        [Theory]
        [InlineData("")]
        [InlineData("[MOTD]OnlyMotd[/MOTD]")]
        [InlineData("[MOTD]BadPort[/MOTD][AD]99999[/AD]")]
        [InlineData("[MOTD]BadPort[/MOTD][AD]abc[/AD]")]
        public void AnnouncementRejectsMalformedPackets(string payload)
        {
            string motd;
            int port;
            Assert.False(MinecraftLanAnnouncement.TryParse(payload, out motd, out port));
        }

        [Fact]
        public async Task ServerProbeDetectsLegacyPingResponse()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Task server = Task.Run(async () =>
            {
                using (TcpClient client = await listener.AcceptTcpClientAsync())
                using (NetworkStream stream = client.GetStream())
                {
                    var req = new byte[1];
                    int read = await stream.ReadAsync(req, 0, 1);
                    if (read == 1 && req[0] == 0xFE)
                    {
                        await stream.WriteAsync(new byte[] { 0xFF, 0x00 }, 0, 2);
                        await stream.FlushAsync();
                    }
                }
            });

            try
            {
                var probe = new MinecraftServerProbe();
                Assert.True(await probe.IsReachableAsync(port, CancellationToken.None));
                await server;
            }
            finally
            {
                listener.Stop();
            }
        }
    }
}
