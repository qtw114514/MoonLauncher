namespace MoonLauncher.Abstractions.Multiplayer
{
    public sealed class FriendRequest
    {
        public string Xuid { get; set; }

        public string Gamertag { get; set; }

        public bool IsOnline { get; set; }
    }
}
