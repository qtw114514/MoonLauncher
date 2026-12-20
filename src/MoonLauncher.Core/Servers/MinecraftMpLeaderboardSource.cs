using System;
using System.Collections.Generic;
using System.Diagnostics;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Servers
{
    public sealed class MinecraftMpLeaderboardSource : IServerLeaderboardSource
    {
        public const string DefaultBaseUrl = "https://minecraft-mp.com";
        public const int DefaultMaxPages = 20;
        public const int DefaultCacheMilliseconds = 600000;
        public const int DefaultPageDelayMilliseconds = 1000;
        public const int DefaultOverallTimeoutMilliseconds = 30000;

        private readonly object _gate = new object();
        private readonly IHttpClient _httpClient;
        private readonly string _baseUrl;
        private readonly int _maxPages;
        private readonly int _cacheMilliseconds;
        private readonly int _pageDelayMilliseconds;
        private readonly int _overallTimeoutMilliseconds;
        private List<NetworkServerSeed> _cache;
        private long _cacheTicks;

        public MinecraftMpLeaderboardSource()
            : this(null, DefaultBaseUrl, DefaultMaxPages, DefaultCacheMilliseconds, DefaultPageDelayMilliseconds, DefaultOverallTimeoutMilliseconds)
        {
        }

        public MinecraftMpLeaderboardSource(
            IHttpClient httpClient,
            string baseUrl,
            int maxPages,
            int cacheMilliseconds,
            int pageDelayMilliseconds,
            int overallTimeoutMilliseconds)
        {
            _httpClient = httpClient ?? new NetHttpClient();
            _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.TrimEnd('/');
            _maxPages = maxPages <= 0 ? DefaultMaxPages : maxPages;
            _cacheMilliseconds = cacheMilliseconds <= 0 ? DefaultCacheMilliseconds : cacheMilliseconds;
            _pageDelayMilliseconds = pageDelayMilliseconds < 0 ? 0 : pageDelayMilliseconds;
            _overallTimeoutMilliseconds = overallTimeoutMilliseconds <= 0 ? DefaultOverallTimeoutMilliseconds : overallTimeoutMilliseconds;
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

                List<NetworkServerSeed> live = TryFetchLeaderboard();
                if (live != null)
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

        private List<NetworkServerSeed> TryFetchLeaderboard()
        {
            var stopwatch = Stopwatch.StartNew();
            var seeds = new List<NetworkServerSeed>();
            for (int page = 1; page <= _maxPages; page++)
            {
                if (stopwatch.ElapsedMilliseconds > _overallTimeoutMilliseconds)
                {
                    return null;
                }

                string url = page == 1
                    ? _baseUrl + "/servers/players/"
                    : _baseUrl + "/servers/players/" + page.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
                string html;
                try
                {
                    html = _httpClient.GetStringAsync(url).Result;
                }
                catch (Exception)
                {
                    return null;
                }

                List<NetworkServerSeed> pageSeeds = MinecraftMpLeaderboardParser.ParsePage(html);
                if (pageSeeds.Count == 0)
                {
                    break;
                }

                seeds.AddRange(pageSeeds);
                if (PageBelowThreshold(pageSeeds) || page >= _maxPages)
                {
                    break;
                }

                if (_pageDelayMilliseconds > 0)
                {
                    System.Threading.Thread.Sleep(_pageDelayMilliseconds);
                }
            }

            return seeds;
        }

        private static bool PageBelowThreshold(List<NetworkServerSeed> pageSeeds)
        {
            for (int i = 0; i < pageSeeds.Count; i++)
            {
                if (pageSeeds[i].SitePlayers > NetworkServerListService.MinOnlinePlayers)
                {
                    return false;
                }
            }

            return pageSeeds.Count > 0;
        }
    }
}
