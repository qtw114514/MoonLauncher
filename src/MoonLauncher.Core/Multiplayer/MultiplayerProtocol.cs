using System;
using System.Globalization;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    internal static class MultiplayerProtocol
    {
        internal static string String(JNode node)
        {
            return node != null && node.Type == JNodeType.String ? node.AsString() : null;
        }

        internal static string RequiredString(JNode node)
        {
            string value = String(node);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw InvalidResponse();
            }

            return value;
        }

        internal static int RequiredPort(JNode node)
        {
            if (node == null || node.Type != JNodeType.Number)
            {
                throw InvalidResponse();
            }

            double number = node.AsNumber();
            int port = (int)number;
            if (number != port || port < 1 || port > 65535)
            {
                throw InvalidResponse();
            }

            return port;
        }

        internal static SessionReference Reference(JNode node)
        {
            if (node == null || node.Type != JNodeType.Object)
            {
                throw InvalidResponse();
            }

            return new SessionReference
            {
                Scid = RequiredString(node["scid"]),
                TemplateName = RequiredString(node["templateName"]),
                Name = RequiredString(node["name"]),
            };
        }

        internal static JNode ReferenceNode(SessionReference reference)
        {
            ValidateReference(reference);
            var node = JNode.CreateObject();
            node["scid"] = JNode.CreateString(reference.Scid);
            node["templateName"] = JNode.CreateString(reference.TemplateName);
            node["name"] = JNode.CreateString(reference.Name);
            return node;
        }

        internal static Room RoomFromSession(JNode session, SessionReference fallback)
        {
            if (session == null || session.Type != JNodeType.Object)
            {
                throw InvalidResponse();
            }

            JNode custom = session["properties"] == null ? null : session["properties"]["custom"];
            if (custom == null || custom.Type != JNodeType.Object)
            {
                throw InvalidResponse();
            }

            SessionReference reference = fallback;
            if (session["sessionRef"] != null)
            {
                reference = Reference(session["sessionRef"]);
            }

            return new Room
            {
                Reference = reference,
                Code = RequiredString(custom["code"]),
                VirtualAddress = RequiredString(custom["vip"]),
                Port = RequiredPort(custom["port"]),
                WorldName = RequiredString(custom["world"]),
            };
        }

        internal static void ValidateReference(SessionReference reference)
        {
            Guid ignored;
            if (reference == null || !Guid.TryParse(reference.Scid, out ignored) ||
                !IsSegment(reference.TemplateName) || !IsSegment(reference.Name))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidSession);
            }
        }

        internal static void ValidateXuid(string xuid)
        {
            ulong ignored;
            if (string.IsNullOrEmpty(xuid) || xuid.Length > 20 ||
                !ulong.TryParse(xuid, NumberStyles.None, CultureInfo.InvariantCulture, out ignored))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidXuid);
            }
        }

        internal static string Segment(string value)
        {
            if (!IsSegment(value))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidSession);
            }

            return Uri.EscapeDataString(value);
        }

        internal static MultiplayerException InvalidResponse()
        {
            return new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse);
        }

        private static bool IsSegment(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64)
            {
                return false;
            }

            foreach (char c in value)
            {
                if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
                {
                    return false;
                }
            }

            return true;
        }
    }
}
