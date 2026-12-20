using System;
using System.Collections.Generic;
using System.Text;

namespace MoonLauncher.Core.Servers
{
    public enum ServerLeaderboardOrigin
    {
        Live = 0,
        Cached = 1,
        Embedded = 2,
    }

    public interface IServerLeaderboardSource
    {
        ServerLeaderboardOrigin LastOrigin { get; }

        bool LastSourceUnavailable { get; }

        List<NetworkServerSeed> LoadSeeds();
    }

    internal static class MinecraftMpLeaderboardParser
    {
        private const string RowMarker = "<tr height=\"120\">";
        private const string ClipboardAttribute = "data-clipboard-text=\"";
        private const string TitleMarker = "server-title-responsive text-dark\"><a href=\"/server-";
        private const string UsersMarker = "fa-users";
        private const string StrongOpen = "<strong>";
        private const string TagOpen = "<span class=\"btn btn-tag btn-xs\">";
        private const string DescriptionOpen = "<div class=\"server-description\">";
        private const string OfflineMarker = "btn-danger";

        public static List<NetworkServerSeed> ParsePage(string html)
        {
            var seeds = new List<NetworkServerSeed>();
            if (string.IsNullOrEmpty(html))
            {
                return seeds;
            }

            int cursor = 0;
            while (true)
            {
                int rowStart = html.IndexOf(RowMarker, cursor, StringComparison.Ordinal);
                if (rowStart < 0)
                {
                    break;
                }

                int rowEnd = html.IndexOf("</tr>", rowStart, StringComparison.Ordinal);
                if (rowEnd < 0)
                {
                    break;
                }

                string row = html.Substring(rowStart, rowEnd - rowStart);
                cursor = rowEnd + 5;

                NetworkServerSeed seed = ParseRow(row);
                if (seed != null)
                {
                    seeds.Add(seed);
                }
            }

            return seeds;
        }

        private static NetworkServerSeed ParseRow(string row)
        {
            if (row.IndexOf(OfflineMarker, StringComparison.Ordinal) >= 0)
            {
                return null;
            }

            string address = ExtractAttributeValue(row, ClipboardAttribute);
            if (string.IsNullOrWhiteSpace(address))
            {
                return null;
            }

            int port;
            string host = ServerAddressSplitter.TrySplitHostAndPort(DecodeEntities(address.Trim()), out port);
            if (host == null)
            {
                return null;
            }

            string name = ExtractName(row);
            if (string.IsNullOrWhiteSpace(name))
            {
                name = host;
            }

            int sitePlayers = ExtractPlayers(row);
            var seed = new NetworkServerSeed
            {
                Name = name,
                Host = host,
                Port = port,
                Description = DecodeEntities(ExtractTagText(row, DescriptionOpen, "</div>")),
                Category = ExtractTags(row),
                SitePlayers = sitePlayers,
                VerifiedOnlineMode = null,
                Source = NetworkServerSource.Network,
            };
            return seed;
        }

        private static string ExtractName(string row)
        {
            int marker = row.IndexOf(TitleMarker, StringComparison.Ordinal);
            if (marker < 0)
            {
                return null;
            }

            int open = row.IndexOf('>', marker + TitleMarker.Length);
            if (open < 0)
            {
                return null;
            }

            int close = row.IndexOf("</a>", open, StringComparison.Ordinal);
            if (close < 0)
            {
                return null;
            }

            return DecodeEntities(row.Substring(open + 1, close - open - 1)).Trim();
        }

        private static int ExtractPlayers(string row)
        {
            int marker = row.IndexOf(UsersMarker, StringComparison.Ordinal);
            if (marker < 0)
            {
                return 0;
            }

            int open = row.IndexOf(StrongOpen, marker, StringComparison.Ordinal);
            if (open < 0)
            {
                return 0;
            }

            int start = open + StrongOpen.Length;
            int close = row.IndexOf("</strong>", start, StringComparison.Ordinal);
            if (close < 0)
            {
                return 0;
            }

            int players;
            return int.TryParse(
                row.Substring(start, close - start).Trim(),
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out players) ? players : 0;
        }

        private static string ExtractTags(string row)
        {
            var builder = new StringBuilder();
            int cursor = 0;
            while (true)
            {
                int open = row.IndexOf(TagOpen, cursor, StringComparison.Ordinal);
                if (open < 0)
                {
                    break;
                }

                int start = open + TagOpen.Length;
                int close = row.IndexOf("</span>", start, StringComparison.Ordinal);
                if (close < 0)
                {
                    break;
                }

                string tag = DecodeEntities(row.Substring(start, close - start)).Trim();
                if (tag.Length > 0)
                {
                    if (builder.Length > 0)
                    {
                        builder.Append(", ");
                    }

                    builder.Append(tag);
                }

                cursor = close + 7;
            }

            return builder.ToString();
        }

        private static string ExtractTagText(string row, string openMarker, string closeMarker)
        {
            int open = row.IndexOf(openMarker, StringComparison.Ordinal);
            if (open < 0)
            {
                return string.Empty;
            }

            int start = open + openMarker.Length;
            int close = row.IndexOf(closeMarker, start, StringComparison.Ordinal);
            if (close < 0)
            {
                return string.Empty;
            }

            return row.Substring(start, close - start).Trim();
        }

        private static string ExtractAttributeValue(string row, string attribute)
        {
            int open = row.IndexOf(attribute, StringComparison.Ordinal);
            if (open < 0)
            {
                return null;
            }

            int start = open + attribute.Length;
            int close = row.IndexOf('"', start);
            if (close < 0)
            {
                return null;
            }

            return row.Substring(start, close - start);
        }

        internal static string DecodeEntities(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('&') < 0)
            {
                return text ?? string.Empty;
            }

            var builder = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c != '&')
                {
                    builder.Append(c);
                    continue;
                }

                int semicolon = text.IndexOf(';', i + 1);
                if (semicolon < 0 || semicolon - i > 8)
                {
                    builder.Append(c);
                    continue;
                }

                string entity = text.Substring(i + 1, semicolon - i - 1);
                string decoded = DecodeEntity(entity);
                if (decoded == null)
                {
                    builder.Append(c);
                    continue;
                }

                builder.Append(decoded);
                i = semicolon;
            }

            return builder.ToString();
        }

        private static string DecodeEntity(string entity)
        {
            switch (entity)
            {
                case "amp": return "&";
                case "lt": return "<";
                case "gt": return ">";
                case "quot": return "\"";
                case "apos": return "'";
                case "nbsp": return " ";
                case "hellip": return "…";
                case "#39":
                case "#039":
                case "#x27":
                case "#X27":
                    return "'";
                default:
                    if (entity.Length > 1 && entity[0] == '#')
                    {
                        int code;
                        if (int.TryParse(
                            entity[1] == 'x' || entity[1] == 'X' ? entity.Substring(2) : entity.Substring(1),
                            entity[1] == 'x' || entity[1] == 'X'
                                ? System.Globalization.NumberStyles.HexNumber
                                : System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out code)
                            && code > 0
                            && code <= 0xFFFF)
                        {
                            return ((char)code).ToString();
                        }
                    }

                    return null;
            }
        }
    }
}
