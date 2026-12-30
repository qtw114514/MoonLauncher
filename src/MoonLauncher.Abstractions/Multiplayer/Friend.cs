namespace MoonLauncher.Abstractions.Multiplayer
{
    public sealed class Friend
    {
        public string Xuid { get; set; }

        public string Gamertag { get; set; }

        public bool IsOnline { get; set; }

        public bool IsMlOnline { get; set; }

        public bool CanInvite { get; set; }
    }
}
