using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public static class MoonLauncherUriParser
    {
        public const string Scheme = "moonlauncher";
        public const string InviteHost = "invite";
        public const string AcceptPath = "/accept";

        public static MultiplayerInvite Parse(string text)
        {
            MultiplayerInvite invite;
            if (!TryParse(text, out invite))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidUri);
            }

            return invite;
        }

        public static bool TryParse(string text, out MultiplayerInvite invite)
        {
            invite = null;
            Uri uri;
            if (string.IsNullOrEmpty(text) || !Uri.TryCreate(text, UriKind.Absolute, out uri) ||
                !string.Equals(uri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(uri.Host, InviteHost, StringComparison.OrdinalIgnoreCase) ||
                uri.AbsolutePath != AcceptPath || uri.Port != -1 || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Fragment))
            {
                return false;
            }

            Dictionary<string, string> query;
            if (!TryParseQuery(uri.Query, out query))
            {
                return false;
            }

            string handle;
            string invited;
            string sender;
            if (!query.TryGetValue("handle", out handle) || !query.TryGetValue("invitedXuid", out invited) ||
                !query.TryGetValue("senderXuid", out sender) || !IsHandle(handle) || !IsXuid(invited) || !IsXuid(sender))
            {
                return false;
            }

            foreach (var pair in query)
            {
                if (pair.Key != "handle" && pair.Key != "invitedXuid" && pair.Key != "senderXuid" && pair.Key != "context")
                {
                    return false;
                }
            }

            string context;
            query.TryGetValue("context", out context);
            if (context != null && (context.Length > 256 || HasControl(context)))
            {
                return false;
            }

            invite = new MultiplayerInvite
            {
                HandleId = Guid.Parse(handle).ToString("D"),
                InvitedXuid = invited,
                SenderXuid = sender,
                Context = context,
                ReceivedAtUtc = DateTime.UtcNow,
            };
            return true;
        }

        public static string CreateInviteUri(MultiplayerInvite invite)
        {
            if (invite == null || !IsHandle(invite.HandleId) || !IsXuid(invite.InvitedXuid) || !IsXuid(invite.SenderXuid) ||
                (invite.Context != null && (invite.Context.Length > 256 || HasControl(invite.Context))))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidInvite);
            }

            string uri = Scheme + "://" + InviteHost + AcceptPath +
                "?handle=" + Uri.EscapeDataString(invite.HandleId) +
                "&invitedXuid=" + Uri.EscapeDataString(invite.InvitedXuid) +
                "&senderXuid=" + Uri.EscapeDataString(invite.SenderXuid);
            if (invite.Context != null)
            {
                uri += "&context=" + Uri.EscapeDataString(invite.Context);
            }

            return uri;
        }

        private static bool TryParseQuery(string text, out Dictionary<string, string> values)
        {
            values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text) || text[0] != '?' || text.Length == 1)
            {
                return false;
            }

            string[] pairs = text.Substring(1).Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                string[] parts = pairs[i].Split('=');
                if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0 && parts[0] != "context")
                {
                    return false;
                }

                string key;
                string value;
                if (!TryDecode(parts[0], out key) || !TryDecode(parts[1], out value) || values.ContainsKey(key))
                {
                    return false;
                }

                values.Add(key, value);
            }

            return true;
        }

        private static bool TryDecode(string text, out string value)
        {
            value = null;
            var bytes = new List<byte>(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '+')
                {
                    return false;
                }

                if (c == '%')
                {
                    if (i + 2 >= text.Length || !IsHex(text[i + 1]) || !IsHex(text[i + 2]))
                    {
                        return false;
                    }

                    bytes.Add((byte)int.Parse(text.Substring(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 2;
                }
                else
                {
                    if (c > 0x7f)
                    {
                        return false;
                    }

                    bytes.Add((byte)c);
                }
            }

            try
            {
                value = new UTF8Encoding(false, true).GetString(bytes.ToArray());
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        private static bool IsHandle(string value)
        {
            Guid handle;
            return Guid.TryParse(value, out handle) && string.Equals(handle.ToString("D"), value, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsXuid(string value)
        {
            ulong ignored;
            return !string.IsNullOrEmpty(value) && value.Length <= 20 &&
                ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ignored);
        }

        private static bool IsHex(char c)
        {
            return c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F';
        }

        private static bool HasControl(string value)
        {
            foreach (char c in value)
            {
                if (char.IsControl(c))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
