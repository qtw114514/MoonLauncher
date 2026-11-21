using System;

namespace MoonLauncher.Abstractions.Multiplayer
{
    public sealed class MultiplayerInvite
    {
        public string HandleId { get; set; }

        public SessionReference Session { get; set; }

        public string SenderXuid { get; set; }

        public string InvitedXuid { get; set; }

        public string Context { get; set; }

        public DateTime ReceivedAtUtc { get; set; }

        public DateTime ExpiresAtUtc { get; set; }
    }
}
