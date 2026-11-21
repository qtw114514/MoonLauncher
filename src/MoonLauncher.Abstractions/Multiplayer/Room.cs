namespace MoonLauncher.Abstractions.Multiplayer
{
    public enum RoomJoinRestriction
    {
        Followed,
        Local,
    }

    public sealed class RoomOptions
    {
        public string SessionName { get; set; }

        public string Code { get; set; }

        public string VirtualAddress { get; set; }

        public int Port { get; set; }

        public string WorldName { get; set; }

        public RoomJoinRestriction JoinRestriction { get; set; }

        public string ConnectionId { get; set; }

        public string SubscriptionId { get; set; }
    }

    public sealed class Room
    {
        public SessionReference Reference { get; set; }

        public string Code { get; set; }

        public string VirtualAddress { get; set; }

        public int Port { get; set; }

        public string WorldName { get; set; }

        public string HostXuid { get; set; }
    }
}
