using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Servers
{
    public static class ServerAddressValidator
    {
        public static bool TryValidate(string address, out string error)
        {
            error = null;
            string text = (address ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                error = L.VersionSettings.ServerAddressEmpty;
                return false;
            }

            if (text.Length > 255)
            {
                error = string.Format(L.VersionSettings.ServerAddressInvalidFormat, address);
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || char.IsControl(c) || c == '/' || c == '\\')
                {
                    error = string.Format(L.VersionSettings.ServerAddressInvalidFormat, address);
                    return false;
                }
            }

            if (text[0] == '[')
            {
                int close = text.IndexOf(']');
                IPAddress ipv6;
                if (close <= 1
                    || !IPAddress.TryParse(text.Substring(1, close - 1), out ipv6)
                    || ipv6.AddressFamily != AddressFamily.InterNetworkV6)
                {
                    error = string.Format(L.VersionSettings.ServerAddressInvalidFormat, address);
                    return false;
                }

                string tail = text.Substring(close + 1);
                if (tail.Length == 0) return true;
                if (tail[0] != ':' || !TryValidatePort(tail.Substring(1)))
                {
                    error = string.Format(L.VersionSettings.ServerAddressInvalidFormat, address);
                    return false;
                }

                return true;
            }

            int firstColon = text.IndexOf(':');
            if (firstColon < 0)
            {
                if (!IsValidHost(text))
                {
                    error = string.Format(L.VersionSettings.ServerAddressInvalidFormat, address);
                    return false;
                }

                return true;
            }

            if (firstColon != text.LastIndexOf(':'))
            {
                IPAddress rawIpv6;
                if (!IPAddress.TryParse(text, out rawIpv6) || rawIpv6.AddressFamily != AddressFamily.InterNetworkV6)
                {
                    error = string.Format(L.VersionSettings.ServerAddressInvalidFormat, address);
                    return false;
                }

                return true;
            }

            string host = text.Substring(0, firstColon);
            string port = text.Substring(firstColon + 1);
            if (!IsValidHost(host) || !TryValidatePort(port))
            {
                error = string.Format(L.VersionSettings.ServerAddressInvalidFormat, address);
                return false;
            }

            return true;
        }

        private static bool TryValidatePort(string portText)
        {
            if (string.IsNullOrEmpty(portText)) return false;
            for (int i = 0; i < portText.Length; i++)
            {
                if (portText[i] < '0' || portText[i] > '9') return false;
            }

            int port;
            return int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port)
                && port >= 1
                && port <= 65535;
        }

        private static bool IsValidHost(string host)
        {
            if (string.IsNullOrEmpty(host) || host.Length > 253) return false;
            if (host[0] == '.' || host[host.Length - 1] == '.') return false;

            string[] labels = host.Split('.');
            for (int i = 0; i < labels.Length; i++)
            {
                string label = labels[i];
                if (label.Length == 0 || label.Length > 63) return false;
                if (label[0] == '-' || label[label.Length - 1] == '-') return false;
                for (int j = 0; j < label.Length; j++)
                {
                    char c = label[j];
                    bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                        || (c >= '0' && c <= '9') || c == '-' || c == '_';
                    if (!ok) return false;
                }
            }

            return true;
        }
    }
}
