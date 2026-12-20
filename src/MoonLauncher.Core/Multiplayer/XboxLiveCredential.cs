using System;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class XboxLiveCredential
    {
        public string Xuid { get; set; }

        public string UserHash { get; set; }

        public string XstsToken { get; set; }

        public string Scid { get; set; }

        public string TemplateName { get; set; }

        public uint TitleId { get; set; }

        internal void Validate()
        {
            ValidateIdentity();
            MultiplayerProtocol.ValidateReference(new Abstractions.Multiplayer.SessionReference
            {
                Scid = Scid,
                TemplateName = TemplateName,
                Name = "validation",
            });

            if (TitleId == 0)
            {
                throw new MultiplayerException(MultiplayerError.AuthenticationRequired, L.Multiplayer.AuthenticationRequired);
            }
        }

        internal void ValidateIdentity()
        {
            MultiplayerProtocol.ValidateXuid(Xuid);

            if (string.IsNullOrWhiteSpace(UserHash) || string.IsNullOrWhiteSpace(XstsToken))
            {
                throw new MultiplayerException(MultiplayerError.AuthenticationRequired, L.Multiplayer.AuthenticationRequired);
            }
        }

        internal string Authorization()
        {
            return "XBL3.0 x=" + UserHash + ";" + XstsToken;
        }
    }
}
