using System;

namespace MoonLauncher.Core.Servers
{
    public sealed class ServerPingResult
    {
        public bool IsOnline { get; private set; }

        public string Motd { get; private set; }

        public string VersionName { get; private set; }

        public int Protocol { get; private set; }

        public int OnlinePlayers { get; private set; }

        public int MaxPlayers { get; private set; }

        public long LatencyMilliseconds { get; private set; }

        public static ServerPingResult Offline()
        {
            return new ServerPingResult { IsOnline = false };
        }

        public static ServerPingResult Online(
            string motd,
            string versionName,
            int protocol,
            int onlinePlayers,
            int maxPlayers,
            long latencyMilliseconds)
        {
            return new ServerPingResult
            {
                IsOnline = true,
                Motd = motd ?? string.Empty,
                VersionName = versionName ?? string.Empty,
                Protocol = protocol,
                OnlinePlayers = onlinePlayers,
                MaxPlayers = maxPlayers,
                LatencyMilliseconds = latencyMilliseconds,
            };
        }
    }
}
