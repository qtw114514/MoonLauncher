using System;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class MoonLauncherUriParserTests
    {
        private const string Handle = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";

        [Fact]
        public void CanonicalInviteRoundTrips()
        {
            var original = new MultiplayerInvite
            {
                HandleId = Handle,
                InvitedXuid = "1234",
                SenderXuid = "5678",
                Context = "hello 世界",
            };

            string text = MoonLauncherUriParser.CreateInviteUri(original);
            MultiplayerInvite parsed = MoonLauncherUriParser.Parse(text);

            Assert.Equal(original.HandleId, parsed.HandleId);
            Assert.Equal(original.InvitedXuid, parsed.InvitedXuid);
            Assert.Equal(original.SenderXuid, parsed.SenderXuid);
            Assert.Equal(original.Context, parsed.Context);
        }

        [Theory]
        [InlineData("https://invite/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=1234&senderXuid=5678")]
        [InlineData("moonlauncher://other/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=1234&senderXuid=5678")]
        [InlineData("moonlauncher://invite/other?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=1234&senderXuid=5678")]
        [InlineData("moonlauncher://invite/accept?handle=not-a-guid&invitedXuid=1234&senderXuid=5678")]
        [InlineData("moonlauncher://invite/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=x&senderXuid=5678")]
        [InlineData("moonlauncher://invite/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=1234&senderXuid=5678&unknown=x")]
        [InlineData("moonlauncher://invite/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&handle=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb&invitedXuid=1234&senderXuid=5678")]
        [InlineData("moonlauncher://invite/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=1234&senderXuid=5678#fragment")]
        [InlineData("moonlauncher://invite/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=1234&senderXuid=5678&context=%FF")]
        [InlineData("moonlauncher://invite/accept?handle=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa&invitedXuid=1234&senderXuid=5678&context=a+b")]
        public void InvalidUrisAreRejected(string text)
        {
            MultiplayerInvite invite;
            Assert.False(MoonLauncherUriParser.TryParse(text, out invite));
            Assert.Null(invite);
        }

        [Fact]
        public void EmptyContextIsAllowedButMissingRequiredValuesAreNot()
        {
            Assert.True(MoonLauncherUriParser.TryParse(
                "moonlauncher://invite/accept?handle=" + Handle + "&invitedXuid=1234&senderXuid=5678&context=", out var invite));
            Assert.Equal(string.Empty, invite.Context);

            Assert.False(MoonLauncherUriParser.TryParse(
                "moonlauncher://invite/accept?handle=&invitedXuid=1234&senderXuid=5678", out _));
        }
    }
}
