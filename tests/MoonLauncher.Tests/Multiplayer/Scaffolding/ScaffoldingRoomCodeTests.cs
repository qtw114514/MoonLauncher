using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class ScaffoldingRoomCodeTests
    {
        [Fact]
        public void CreatedRoomCodeParsesBackWithIdenticalNetworkParameters()
        {
            for (int i = 0; i < 32; i++)
            {
                ScaffoldingRoomCode created = ScaffoldingRoomCode.Create();
                ScaffoldingRoomCode parsed;

                Assert.Equal(21, created.Code.Length);
                Assert.StartsWith("U/", created.Code);
                Assert.StartsWith("scaffolding-mc-", created.NetworkName);
                Assert.Equal(24, created.NetworkName.Length);
                Assert.Equal(9, created.NetworkSecret.Length);
                Assert.True(ScaffoldingRoomCode.TryParse(created.Code, out parsed));
                Assert.Equal(created.Code, parsed.Code);
                Assert.Equal(created.NetworkName, parsed.NetworkName);
                Assert.Equal(created.NetworkSecret, parsed.NetworkSecret);
            }
        }

        [Fact]
        public void ParsesOfficialSpecExampleAndDerivesNetworkIdentity()
        {
            ScaffoldingRoomCode parsed;

            Assert.True(ScaffoldingRoomCode.TryParse("U/YNZE-U61D-2206-HXRG", out parsed));
            Assert.Equal("U/YNZE-U61D-2206-HXRG", parsed.Code);
            Assert.Equal("scaffolding-mc-YNZE-U61D", parsed.NetworkName);
            Assert.Equal("2206-HXRG", parsed.NetworkSecret);
        }

        [Fact]
        public void NormalizesLowercaseAndAmbiguousCharactersAndExtractsFromSurroundingText()
        {
            ScaffoldingRoomCode created = ScaffoldingRoomCode.Create();
            string wrapped = "join my room: " + created.Code.ToLowerInvariant().Replace('1', 'i').Replace('0', 'o') + " now!";
            ScaffoldingRoomCode parsed;

            Assert.True(ScaffoldingRoomCode.TryParse(wrapped, out parsed));
            Assert.Equal(created.Code, parsed.Code);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("MOON-1234-5678")]
        [InlineData("U/0000-0000-0000-0001")]
        [InlineData("U/SHORT")]
        public void RejectsInvalidRoomCodes(string input)
        {
            ScaffoldingRoomCode parsed;
            Assert.False(ScaffoldingRoomCode.TryParse(input, out parsed));
            Assert.Null(parsed);
        }
    }
}
