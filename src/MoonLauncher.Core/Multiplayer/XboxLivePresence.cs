using MoonLauncher.Abstractions.Multiplayer;

namespace MoonLauncher.Core.Multiplayer
{
    public static class XboxLivePresence
    {
        public const string ClientName = "MoonLauncher";
        public const int ProtocolVersion = 1;
        public const int DefaultRefreshSeconds = 60;
        public const int DefaultMaxAgeSeconds = 180;

        private const string SessionNamePrefix = "ml-";

        public static SessionReference ReferenceForUser(XboxInviteConfig config, string xuid)
        {
            MultiplayerProtocol.ValidateXuid(xuid);
            return new SessionReference
            {
                Scid = config.Scid,
                TemplateName = config.TemplateName,
                Name = SessionNamePrefix + xuid,
            };
        }
    }
}
