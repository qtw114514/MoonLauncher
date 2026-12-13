using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public sealed class PlayerKindTests
    {
        [Fact]
        public void PlayerKindsUseLocalizedLabels()
        {
            Assert.Equal(L.MultiplayerUi.PlayerHost, L.MultiplayerUi.PlayerKind("HOST"));
            Assert.Equal(L.MultiplayerUi.PlayerLocal, L.MultiplayerUi.PlayerKind("LOCAL"));
            Assert.Equal(L.MultiplayerUi.PlayerGuest, L.MultiplayerUi.PlayerKind("GUEST"));
        }

        [Fact]
        public void UnknownPlayerKindRemainsVisible()
        {
            Assert.Equal("UNKNOWN", L.MultiplayerUi.PlayerKind("UNKNOWN"));
            Assert.Equal(string.Empty, L.MultiplayerUi.PlayerKind(null));
        }
    }
}
