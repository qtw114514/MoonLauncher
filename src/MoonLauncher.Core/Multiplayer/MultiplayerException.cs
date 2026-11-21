using System;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public enum MultiplayerError
    {
        AuthenticationRequired,
        Unauthorized,
        NotFound,
        InvalidResponse,
        InvalidRequest,
        InviteExpired,
        InviteReplayed,
        InviteWrongUser,
        TransportClosed,
        Unsupported,
        RequestFailed,
    }

    public sealed class MultiplayerException : Exception
    {
        public MultiplayerException(MultiplayerError error, string message)
            : base(message)
        {
            Error = error;
        }

        public MultiplayerException(MultiplayerError error, string message, Exception innerException)
            : base(message, innerException)
        {
            Error = error;
        }

        public MultiplayerError Error { get; private set; }

        public int HttpStatus { get; internal set; }

        internal static MultiplayerException FromStatus(int status)
        {
            if (status == 401 || status == 403)
            {
                return new MultiplayerException(MultiplayerError.Unauthorized, L.Multiplayer.Unauthorized) { HttpStatus = status };
            }

            if (status == 404 || status == 410)
            {
                return new MultiplayerException(MultiplayerError.NotFound, L.Multiplayer.RoomNotFound) { HttpStatus = status };
            }

            return new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed) { HttpStatus = status };
        }
    }
}
