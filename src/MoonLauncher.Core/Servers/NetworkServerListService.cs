using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Servers
{
    public sealed class NetworkServerListItem
    {
        public NetworkServerSeed Seed { get; internal set; }

        public ServerPingResult Status { get; internal set; }
    }

    public sealed class NetworkServerListRefreshResult
    {
        public List<NetworkServerListItem> Items { get; internal set; }

        public ServerLeaderboardOrigin Origin { get; internal set; }

        public bool SourceUnavailable { get; internal set; }
    }

    public sealed class NetworkServerListService
    {
        public const int MinOnlinePlayers = 100;
        public const int MaxConcurrentPings = 32;

        private readonly IServerLeaderboardSource _leaderboardSource;
        private readonly CustomServerStore _customStore;
        private readonly IMinecraftServerPinger _pinger;

        public NetworkServerListService()
            : this(null, null, null)
        {
        }

        public NetworkServerListService(
            IServerLeaderboardSource leaderboardSource,
            CustomServerStore customStore,
            IMinecraftServerPinger pinger)
        {
            _leaderboardSource = leaderboardSource ?? new MclistsServerSource();
            _customStore = customStore ?? new CustomServerStore();
            _pinger = pinger ?? new MinecraftServerPinger();
        }

        public async Task<NetworkServerListRefreshResult> RefreshAsync(CancellationToken cancellationToken)
        {
            List<NetworkServerSeed> networkSeeds = await Task.Run(() => _leaderboardSource.LoadSeeds(), cancellationToken).ConfigureAwait(false);
            IList<NetworkServerSeed> customSeeds = _customStore.Load();

            var seeds = new List<NetworkServerSeed>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NetworkServerSeed seed in customSeeds)
            {
                if (seed == null || string.IsNullOrWhiteSpace(seed.Host))
                {
                    continue;
                }

                string key = BuildKey(seed.Host, seed.Port);
                if (seen.Add(key))
                {
                    seeds.Add(seed);
                }
            }

            foreach (NetworkServerSeed seed in networkSeeds)
            {
                if (seed == null || string.IsNullOrWhiteSpace(seed.Host))
                {
                    continue;
                }

                string key = BuildKey(seed.Host, seed.Port);
                if (seen.Add(key))
                {
                    seeds.Add(seed);
                }
            }

            var items = new NetworkServerListItem[seeds.Count];
            using (var semaphore = new SemaphoreSlim(MaxConcurrentPings))
            {
                var tasks = new Task[seeds.Count];
                for (int i = 0; i < seeds.Count; i++)
                {
                    NetworkServerSeed seed = seeds[i];
                    await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                    tasks[i] = PingOneAsync(seed, items, i, cancellationToken).ContinueWith(
                        task => semaphore.Release(), TaskContinuationOptions.ExecuteSynchronously);
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            var filtered = new List<NetworkServerListItem>(items.Length);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkServerListItem item = items[i];
                if (item == null || item.Seed == null)
                {
                    continue;
                }

                if (item.Seed.Source == NetworkServerSource.Network)
                {
                    if (item.Status == null || !item.Status.IsOnline || item.Status.OnlinePlayers <= MinOnlinePlayers)
                    {
                        continue;
                    }
                }
                else if (item.Seed.Source == NetworkServerSource.Mclists)
                {
                    if (item.Status == null || !item.Status.IsOnline)
                    {
                        continue;
                    }
                }

                filtered.Add(item);
            }

            filtered.Sort(CompareItems);
            return new NetworkServerListRefreshResult
            {
                Items = filtered,
                Origin = _leaderboardSource.LastOrigin,
                SourceUnavailable = _leaderboardSource.LastSourceUnavailable,
            };
        }

        private async Task PingOneAsync(NetworkServerSeed seed, NetworkServerListItem[] items, int index, CancellationToken cancellationToken)
        {
            ServerPingResult status;
            try
            {
                status = await _pinger.QueryAsync(seed.Host, seed.Port, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                status = ServerPingResult.Offline();
            }

            items[index] = new NetworkServerListItem { Seed = seed, Status = status };
        }

        private static int CompareItems(NetworkServerListItem left, NetworkServerListItem right)
        {
            int leftOnline = left.Status != null && left.Status.IsOnline ? left.Status.OnlinePlayers : -1;
            int rightOnline = right.Status != null && right.Status.IsOnline ? right.Status.OnlinePlayers : -1;
            if (leftOnline != rightOnline)
            {
                return rightOnline - leftOnline;
            }

            return string.Compare(left.Seed.Name, right.Seed.Name, StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildKey(string host, int port)
        {
            return (host ?? string.Empty).Trim().ToUpperInvariant() + "|" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
