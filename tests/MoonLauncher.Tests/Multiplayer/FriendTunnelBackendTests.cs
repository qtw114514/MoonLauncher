using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class FriendTunnelBackendTests
    {
        [Fact]
        public async Task HostedRoomCanBeReadThroughLoopbackInvite()
        {
            DateTime now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var transport = new LoopbackFriendTunnelTransport();
            var backend = new FriendTunnelBackend(transport, "1234", new List<Friend>
            {
                new Friend { Xuid = "1234", Gamertag = "Alex", IsOnline = true, CanInvite = true },
            }, new InviteReplayGuard(() => now));
            Room hosted = await backend.CreateRoomAsync(new RoomOptions
            {
                Code = "code",
                VirtualAddress = "loopback://room/hosted",
                Port = 25565,
                WorldName = "World",
            }, CancellationToken.None);
            MultiplayerInvite invite = await backend.InviteAsync(hosted.Reference, "1234", CancellationToken.None);
            invite.ReceivedAtUtc = now;
            invite.ExpiresAtUtc = now.AddMinutes(10);

            Room joined = await backend.AcceptInviteAsync(invite, CancellationToken.None);

            Assert.Equal(hosted.Code, joined.Code);
            Assert.Equal(hosted.Port, joined.Port);
            Assert.Equal(hosted.WorldName, joined.WorldName);
            Assert.Equal("1234", joined.HostXuid);
            await Assert.ThrowsAsync<MultiplayerException>(() => backend.AcceptInviteAsync(invite, CancellationToken.None));
            await backend.CloseRoomAsync(hosted.Reference, CancellationToken.None);
        }
    }
}
