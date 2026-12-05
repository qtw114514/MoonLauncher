using System;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class OfflineAccountTests
    {
        [Fact]
        public void SessionMatchesOfflineGameSession()
        {
            IGameSession session = new OfflineAccount("Steve").ToSession();
            IGameSession expected = new OfflineGameSession("Steve");

            Assert.Equal(expected.PlayerName, session.PlayerName);
            Assert.Equal(expected.Uuid, session.Uuid);
            Assert.Equal(expected.AccessToken, session.AccessToken);
            Assert.Equal("legacy", session.UserType);
            Assert.Null(session.Xuid);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("name with space")]
        [InlineData("0123456789abcdefg")]
        [InlineData("玩家")]
        [InlineData("Steve!")]
        [InlineData("Steve-1")]
        public void InvalidNamesRejected(string name)
        {
            Assert.Throws<ArgumentException>(() => new OfflineAccount(name));
        }

        [Fact]
        public void BoundaryNameAccepted()
        {
            var account = new OfflineAccount("Player_012345678");

            Assert.Equal("Player_012345678", account.UserName);
            Assert.Equal(AccountKind.Offline, account.Kind);
        }
    }
}
