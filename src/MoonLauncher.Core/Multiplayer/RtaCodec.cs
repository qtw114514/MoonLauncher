using System;
using System.Globalization;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Multiplayer
{
    public enum RtaMessageKind
    {
        Subscribe = 1,
        Unsubscribe = 2,
        Event = 3,
        Resync = 1000,
        Unknown = -1,
    }

    public sealed class RtaMessage
    {
        public RtaMessageKind Kind { get; set; }

        public int SequenceId { get; set; }

        public int Status { get; set; }

        public string SubscriptionId { get; set; }

        public JNode Data { get; set; }
    }

    public sealed class RtaEvent
    {
        public string SubscriptionId { get; set; }

        public JNode Data { get; set; }
    }

    public static class RtaCodec
    {
        public static string EncodeSubscribe(int sequenceId, string resource)
        {
            if (sequenceId < 0 || string.IsNullOrWhiteSpace(resource))
            {
                throw new ArgumentException("invalid RTA subscription");
            }

            var message = JNode.CreateArray();
            message.Add(JNode.CreateNumber(1));
            message.Add(JNode.CreateNumber(sequenceId));
            message.Add(JNode.CreateString(resource));
            return message.Serialize();
        }

        public static string EncodeUnsubscribe(int sequenceId, string subscriptionId)
        {
            if (sequenceId < 0 || string.IsNullOrWhiteSpace(subscriptionId))
            {
                throw new ArgumentException("invalid RTA unsubscription");
            }

            var message = JNode.CreateArray();
            message.Add(JNode.CreateNumber(2));
            message.Add(JNode.CreateNumber(sequenceId));
            message.Add(JNode.CreateString(subscriptionId));
            return message.Serialize();
        }

        public static RtaMessage Decode(string text)
        {
            JNode root;
            try
            {
                root = JNode.Parse(text);
            }
            catch (FormatException ex)
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, Localization.L.Multiplayer.InvalidResponse, ex);
            }

            if (root.Type != JNodeType.Array || root.Count == 0)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            int type = Integer(root.Get(0));
            var message = new RtaMessage { Kind = (RtaMessageKind)type };
            switch (message.Kind)
            {
                case RtaMessageKind.Subscribe:
                    RequireCount(root, 5);
                    message.SequenceId = Integer(root.Get(1));
                    message.Status = Integer(root.Get(2));
                    message.SubscriptionId = Identifier(root.Get(3));
                    message.Data = root.Get(4);
                    break;
                case RtaMessageKind.Unsubscribe:
                    RequireCount(root, 3);
                    message.SequenceId = Integer(root.Get(1));
                    message.Status = Integer(root.Get(2));
                    break;
                case RtaMessageKind.Event:
                    RequireCount(root, 3);
                    message.SubscriptionId = Identifier(root.Get(1));
                    message.Data = root.Get(2);
                    break;
                case RtaMessageKind.Resync:
                    break;
                default:
                    message.Kind = RtaMessageKind.Unknown;
                    break;
            }

            return message;
        }

        private static int Integer(JNode node)
        {
            if (node == null || node.Type != JNodeType.Number)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            double value = node.AsNumber();
            int integer = (int)value;
            if (value != integer || value < 0 || value > int.MaxValue)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            return integer;
        }

        private static string Identifier(JNode node)
        {
            if (node != null && node.Type == JNodeType.String && !string.IsNullOrEmpty(node.AsString()))
            {
                return node.AsString();
            }

            if (node != null && node.Type == JNodeType.Number)
            {
                double value = node.AsNumber();
                long integer = (long)value;
                if (value == integer && value >= 0)
                {
                    return integer.ToString(CultureInfo.InvariantCulture);
                }
            }

            throw MultiplayerProtocol.InvalidResponse();
        }

        private static void RequireCount(JNode node, int count)
        {
            if (node.Count != count)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }
        }
    }
}
