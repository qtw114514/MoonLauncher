using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class MultiplayerBackendSelectorTests
    {
        [Fact]
        public void CompleteMicrosoftAccountUsesXboxBackend()
        {
            var account = Microsoft("xsts");
            var xbox = new StubBackend(MultiplayerBackendKind.XboxLive);
            var tunnel = new StubBackend(MultiplayerBackendKind.FriendTunnel);
            var selector = new MultiplayerBackendSelector(_ => xbox, _ => tunnel);

            Assert.Same(xbox, selector.Select(account));
            Assert.Equal(MultiplayerBackendKind.XboxLive, MultiplayerBackendSelector.SelectKind(account));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void MissingXstsFallsBackToFriendTunnel(string token)
        {
            var account = Microsoft(token);
            var xbox = new StubBackend(MultiplayerBackendKind.XboxLive);
            var tunnel = new StubBackend(MultiplayerBackendKind.FriendTunnel);
            var selector = new MultiplayerBackendSelector(_ => xbox, _ => tunnel);

            Assert.Same(tunnel, selector.Select(account));
        }

        [Fact]
        public void OfflineAndThirdPartyAccountsUseFriendTunnel()
        {
            Assert.Equal(MultiplayerBackendKind.FriendTunnel,
                MultiplayerBackendSelector.SelectKind(new OfflineAccount("Alex")));
            Assert.Equal(MultiplayerBackendKind.FriendTunnel,
                MultiplayerBackendSelector.SelectKind(new YggdrasilAccount { UserName = "Alex" }));
        }

        private static MicrosoftAccount Microsoft(string token)
        {
            return new MicrosoftAccount
            {
                UserName = "Alex",
                Xuid = "1234",
                XstsUhs = "uhs",
                XstsToken = token,
            };
        }

        private sealed class StubBackend : IMultiplayerBackend
        {
            internal StubBackend(MultiplayerBackendKind kind)
            {
                Kind = kind;
            }

            public MultiplayerBackendKind Kind { get; }

            public Task<IList<Friend>> GetFriendsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<Room> CreateRoomAsync(RoomOptions options, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<Room> GetRoomAsync(SessionReference reference, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<MultiplayerInvite> InviteAsync(SessionReference reference, string invitedXuid, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<Room> AcceptInviteAsync(MultiplayerInvite invite, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task CloseRoomAsync(SessionReference reference, CancellationToken cancellationToken) => throw new NotSupportedException();
        }
    }
}
