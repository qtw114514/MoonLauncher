using System;
using System.Collections.Generic;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Servers
{
    public interface INetworkServerManifestProvider
    {
        bool LastFetchSucceeded { get; }

        List<NetworkServerSeed> LoadSeeds();
    }

    public sealed class NetworkServerManifestProvider : INetworkServerManifestProvider
    {
        private readonly IHttpClient _httpClient;
        private readonly string _url;

        public NetworkServerManifestProvider() : this(null, NetworkServerManifest.ManifestUrl)
        {
        }

        public NetworkServerManifestProvider(IHttpClient httpClient, string url)
        {
            _httpClient = httpClient ?? new NetHttpClient();
            _url = string.IsNullOrWhiteSpace(url) ? NetworkServerManifest.ManifestUrl : url;
        }

        public bool LastFetchSucceeded { get; private set; }

        public List<NetworkServerSeed> LoadSeeds()
        {
            string json = null;
            LastFetchSucceeded = false;
            try
            {
                json = _httpClient.GetStringAsync(_url).Result;
                List<NetworkServerSeed> seeds;
                if (NetworkServerManifest.TryParse(json, out seeds))
                {
                    LastFetchSucceeded = true;
                    return seeds;
                }
            }
            catch (Exception)
            {
            }

            List<NetworkServerSeed> fallback;
            NetworkServerManifest.TryParse(NetworkServerManifest.EmbeddedManifestJson, out fallback);
            return fallback ?? new List<NetworkServerSeed>();
        }
    }
}
