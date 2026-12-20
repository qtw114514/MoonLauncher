using System;
using System.Globalization;
using System.Net;

namespace MoonLauncher.Core.Servers
{
    internal static class ServerAddressSplitter
    {
        public static string TrySplitHostAndPort(string address, out int port)
        {
            port = MinecraftServerPinger.DefaultPort;
            if (string.IsNullOrWhiteSpace(address))
            {
                return null;
            }

            string text = address.Trim();
            if (text[0] == '[')
            {
                int close = text.IndexOf(']');
                if (close <= 1)
                {
                    return null;
                }

                string host = text.Substring(1, close - 1);
                string tail = text.Substring(close + 1);
                if (tail.Length > 0)
                {
                    if (tail[0] != ':' || !TryParsePort(tail.Substring(1), out port))
                    {
                        return null;
                    }
                }

                return IsValidHostPart(host) ? host : null;
            }

            int firstColon = text.IndexOf(':');
            if (firstColon < 0)
            {
                return IsValidHostPart(text) ? text : null;
            }

            if (firstColon != text.LastIndexOf(':'))
            {
                IPAddress ipv6;
                if (!IPAddress.TryParse(text, out ipv6) || ipv6.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
                {
                    return null;
                }

                return text;
            }

            string head = text.Substring(0, firstColon);
            string tailPort = text.Substring(firstColon + 1);
            if (!TryParsePort(tailPort, out port) || !IsValidHostPart(head))
            {
                return null;
            }

            return head;
        }

        private static bool TryParsePort(string text, out int port)
        {
            port = 0;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port)
                && port >= 1
                && port <= 65535;
        }

        private static bool IsValidHostPart(string host)
        {
            string ignored;
            return ServerAddressValidator.TryValidate(host, out ignored);
        }
    }
}
