using System;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class InviteReplayGuardTests
    {
        private static readonly DateTime Now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void SameHandleCannotBeAcceptedTwice()
        {
            var guard = new InviteReplayGuard(() => Now);
            MultiplayerInvite invite = Invite();

            Assert.True(guard.TryAccept(invite, "1234"));
            Assert.False(guard.TryAccept(invite, "1234"));
        }

        [Fact]
        public void RecipientAndExpirationAreEnforced()
        {
            var guard = new InviteReplayGuard(() => Now);
            Assert.False(guard.TryAccept(Invite(), "9999"));

            MultiplayerInvite expired = Invite();
            expired.ExpiresAtUtc = Now.AddSeconds(-1);
            Assert.False(guard.TryAccept(expired, "1234"));
        }

        [Fact]
        public void ExpiredSeenHandleCanBePrunedWithoutAllowingOldInvite()
        {
            DateTime now = Now;
            var guard = new InviteReplayGuard(() => now);
            MultiplayerInvite first = Invite();
            first.ExpiresAtUtc = now.AddMinutes(1);
            Assert.True(guard.TryAccept(first, "1234"));

            now = now.AddMinutes(2);
            Assert.False(guard.TryAccept(first, "1234"));
            MultiplayerInvite second = Invite();
            second.HandleId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
            Assert.True(guard.TryAccept(second, "1234"));
        }

        [Fact]
        public void InviteFromFarFutureIsRejected()
        {
            var guard = new InviteReplayGuard(() => Now);
            MultiplayerInvite invite = Invite();
            invite.ReceivedAtUtc = Now.AddMinutes(6);
            invite.ExpiresAtUtc = Now.AddMinutes(16);

            Assert.False(guard.TryAccept(invite, "1234"));
        }

        private static MultiplayerInvite Invite()
        {
            return new MultiplayerInvite
            {
                HandleId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                InvitedXuid = "1234",
                SenderXuid = "5678",
                ReceivedAtUtc = Now,
                ExpiresAtUtc = Now.AddMinutes(10),
            };
        }
    }
}
