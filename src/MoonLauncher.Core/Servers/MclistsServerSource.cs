using System;
using System.Collections.Generic;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Servers
{
    public sealed class MclistsServerSource : IServerLeaderboardSource
    {
        public const string DefaultBaseUrl = "https://www.mclists.cn";
        public const int PageSize = 50;
        public const int DefaultMaxPages = 2;
        public const int DefaultCacheMilliseconds = 300000;

        private readonly object _gate = new object();
        private readonly IHttpClient _httpClient;
        private readonly string _baseUrl;
        private readonly int _maxPages;
        private readonly int _cacheMilliseconds;
        private List<NetworkServerSeed> _cache;
        private long _cacheTicks;

        public MclistsServerSource()
            : this(null, DefaultBaseUrl, DefaultMaxPages, DefaultCacheMilliseconds)
        {
        }

        public MclistsServerSource(IHttpClient httpClient, string baseUrl = null, int maxPages = DefaultMaxPages, int cacheMilliseconds = DefaultCacheMilliseconds)
        {
            _httpClient = httpClient ?? new NetHttpClient();
            _baseUrl = (string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl).TrimEnd('/');
            _maxPages = maxPages <= 0 ? DefaultMaxPages : maxPages;
            _cacheMilliseconds = cacheMilliseconds <= 0 ? DefaultCacheMilliseconds : cacheMilliseconds;
        }

        public ServerLeaderboardOrigin LastOrigin { get; private set; }

        public bool LastSourceUnavailable { get; private set; }

        public List<NetworkServerSeed> LoadSeeds()
        {
            lock (_gate)
            {
                long now = Environment.TickCount;
                long elapsed = unchecked(now - _cacheTicks);
                if (_cache != null && elapsed >= 0 && elapsed < _cacheMilliseconds)
                {
                    LastOrigin = ServerLeaderboardOrigin.Cached;
                    LastSourceUnavailable = false;
                    return new List<NetworkServerSeed>(_cache);
                }

                List<NetworkServerSeed> live = TryFetch();
                if (live != null && live.Count > 0)
                {
                    _cache = live;
                    _cacheTicks = now;
                    LastOrigin = ServerLeaderboardOrigin.Live;
                    LastSourceUnavailable = false;
                    return new List<NetworkServerSeed>(live);
                }

                if (_cache != null)
                {
                    LastOrigin = ServerLeaderboardOrigin.Cached;
                    LastSourceUnavailable = true;
                    return new List<NetworkServerSeed>(_cache);
                }

                List<NetworkServerSeed> embedded;
                NetworkServerManifest.TryParse(NetworkServerManifest.EmbeddedManifestJson, out embedded);
                LastOrigin = ServerLeaderboardOrigin.Embedded;
                LastSourceUnavailable = true;
                return embedded ?? new List<NetworkServerSeed>();
            }
        }

        public static List<NetworkServerSeed> ParseSeeds(JNode root)
        {
            var result = new List<NetworkServerSeed>();
            JNode data = Child(root, "data");
            if (data == null || data.Type != JNodeType.Array)
            {
                return result;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < data.Count; i++)
            {
                JNode item = data.Get(i);
                string host = Text(item, "address");
                if (!IsValidHost(host))
                {
                    continue;
                }

                string status = Text(item, "status");
                if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "online", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                JNode portNode = Child(item, "port");
                int port = MinecraftServerPinger.DefaultPort;
                if (portNode != null && portNode.Type == JNodeType.Number)
                {
                    port = (int)portNode.AsNumber();
                }
                else if (!string.IsNullOrWhiteSpace(Text(item, "port")))
                {
                    int.TryParse(Text(item, "port"), out port);
                }

                if (port < 1 || port > 65535)
                {
                    continue;
                }

                string key = host.ToUpperInvariant() + "|" + port;
                if (!seen.Add(key))
                {
                    continue;
                }

                JNode category = Child(item, "category");
                JNode players = Child(item, "players");
                string endpoint = Text(item, "endpoint");
                string name = StripFormatting(Text(item, "name"));

                result.Add(new NetworkServerSeed
                {
                    Name = string.IsNullOrWhiteSpace(name) ? (string.IsNullOrWhiteSpace(endpoint) ? host : endpoint) : name,
                    Host = host.Trim(),
                    Port = port,
                    Description = StripFormatting(Text(item, "description")),
                    Category = category == null ? null : StripFormatting(Text(category, "name")),
                    ListedVersion = StripFormatting(Text(item, "version")),
                    SourceUrl = Text(item, "url"),
                    SitePlayers = players == null ? 0 : (int)SafeNumber(Child(players, "online")),
                    Source = NetworkServerSource.Mclists,
                });
            }

            return result;
        }

        public static string StripFormatting(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('§') < 0)
            {
                return text ?? string.Empty;
            }

            var chars = new char[text.Length];
            int length = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '§' && i + 1 < text.Length)
                {
                    i++;
                    continue;
                }

                chars[length++] = text[i];
            }

            return new string(chars, 0, length).Trim();
        }

        private List<NetworkServerSeed> TryFetch()
        {
            var seeds = new List<NetworkServerSeed>();
            try
            {
                for (int page = 1; page <= _maxPages; page++)
                {
                    string url = _baseUrl + "/api/v2/servers?limit=" + PageSize + "&page=" + page + "&sort=recommended";
                    JNode root = _httpClient.GetJsonAsync(url).GetAwaiter().GetResult();
                    List<NetworkServerSeed> pageSeeds = ParseSeeds(root);
                    if (pageSeeds.Count == 0)
                    {
                        break;
                    }

                    seeds.AddRange(pageSeeds);
                    if (pageSeeds.Count < PageSize)
                    {
                        break;
                    }
                }

                return seeds;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static JNode Child(JNode node, string key)
        {
            return node != null && node.Type == JNodeType.Object ? node[key] : null;
        }

        private static string Text(JNode node, string key)
        {
            JNode value = Child(node, key);
            if (value == null || value.Type != JNodeType.String)
            {
                return string.Empty;
            }

            return value.AsString() ?? string.Empty;
        }

        private static double SafeNumber(JNode node)
        {
            return node != null && node.Type == JNodeType.Number ? node.AsNumber() : 0;
        }

        private static bool IsValidHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host) || host.Length > 253)
            {
                return false;
            }

            for (int i = 0; i < host.Length; i++)
            {
                char c = host[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
