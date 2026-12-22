using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Servers;

namespace MoonLauncher.ViewModels.Multiplayer
{
    public sealed partial class MultiplayerViewModel
    {
        private const int ServerListAutoRefreshMilliseconds = 60000;
        private const int ServerListTimerPeriodMilliseconds = 15000;

        private readonly NetworkServerListService _serverListService;
        private readonly CustomServerStore _customServerStore;
        private readonly object _serverListGate = new object();
        private Timer _serverListTimer;
        private List<NetworkServerRow> _networkServers = new List<NetworkServerRow>();
        private bool _isRefreshingServers;
        private bool _isAddingServer;
        private string _serverListNotice = string.Empty;
        private string _newServerName = string.Empty;
        private string _newServerAddress = string.Empty;
        private long _lastServerRefreshTicks = -ServerListAutoRefreshMilliseconds;

        public IList<NetworkServerRow> NetworkServers
        {
            get { return _networkServers; }
            private set
            {
                _networkServers = value == null ? new List<NetworkServerRow>() : new List<NetworkServerRow>(value);
                RaisePropertyChanged("NetworkServers");
                RaisePropertyChanged("HasNetworkServers");
                RaisePropertyChanged("ShowsServerListEmpty");
            }
        }

        public bool HasNetworkServers
        {
            get { return _networkServers.Count > 0; }
        }

        public bool ShowsServerListEmpty
        {
            get { return !HasNetworkServers && !IsRefreshingServers; }
        }

        public bool IsRefreshingServers
        {
            get { return _isRefreshingServers; }
            private set
            {
                if (_isRefreshingServers == value)
                {
                    return;
                }

                _isRefreshingServers = value;
                RaisePropertyChanged("IsRefreshingServers");
                RaisePropertyChanged("ShowsServerListEmpty");
                RefreshServersCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsAddingServer
        {
            get { return _isAddingServer; }
            set
            {
                if (_isAddingServer == value)
                {
                    return;
                }

                _isAddingServer = value;
                RaisePropertyChanged("IsAddingServer");
            }
        }

        public string ServerListNotice
        {
            get { return _serverListNotice; }
            private set
            {
                string next = value ?? string.Empty;
                if (_serverListNotice == next)
                {
                    return;
                }

                _serverListNotice = next;
                RaisePropertyChanged("ServerListNotice");
                RaisePropertyChanged("HasServerListNotice");
            }
        }

        public bool HasServerListNotice
        {
            get { return ServerListNotice.Length > 0; }
        }

        public string NewServerName
        {
            get { return _newServerName; }
            set { SetInput(ref _newServerName, value, "NewServerName"); }
        }

        public string NewServerAddress
        {
            get { return _newServerAddress; }
            set
            {
                string next = value ?? string.Empty;
                if (_newServerAddress == next)
                {
                    return;
                }

                _newServerAddress = next;
                RaisePropertyChanged("NewServerAddress");
                AddCustomServerCommand.RaiseCanExecuteChanged();
            }
        }

        public bool CanAddCustomServer
        {
            get { return !IsBusy && NewServerAddress.Trim().Length > 0; }
        }

        public string ServerListHeaderLabel { get { return L.MultiplayerUi.ServerListHeader; } }

        private async Task RefreshServersAsync()
        {
            lock (_serverListGate)
            {
                if (_isRefreshingServers)
                {
                    return;
                }

                _isRefreshingServers = true;
            }

            RunOnUi(() =>
            {
                RaisePropertyChanged("IsRefreshingServers");
                RaisePropertyChanged("ShowsServerListEmpty");
                RefreshServersCommand.RaiseCanExecuteChanged();
            });
            try
            {
                NetworkServerListRefreshResult result = await _serverListService.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() => ApplyServerListResult(result));
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() =>
                {
                    _isRefreshingServers = false;
                    RaisePropertyChanged("IsRefreshingServers");
                    RaisePropertyChanged("ShowsServerListEmpty");
                    RefreshServersCommand.RaiseCanExecuteChanged();
                });
            }
        }

        private void ApplyServerListResult(NetworkServerListRefreshResult result)
        {
            _lastServerRefreshTicks = Environment.TickCount;
            var rows = new List<NetworkServerRow>();
            if (result != null && result.Items != null)
            {
                for (int i = 0; i < result.Items.Count; i++)
                {
                    rows.Add(new NetworkServerRow(result.Items[i]));
                }
            }

            NetworkServers = rows;
            if (result == null)
            {
                ServerListNotice = string.Empty;
                return;
            }

            if (result.SourceUnavailable && result.Origin == ServerLeaderboardOrigin.Cached)
            {
                ServerListNotice = L.MultiplayerUi.ServerListSourceUnavailableCached;
            }
            else if (result.Origin == ServerLeaderboardOrigin.Embedded)
            {
                ServerListNotice = L.MultiplayerUi.ServerListDegraded;
            }
            else
            {
                ServerListNotice = string.Empty;
            }
        }

        internal void EnsureServerListAutoRefresh()
        {
            EnsureServerListTimer();
            long elapsed = unchecked(Environment.TickCount - _lastServerRefreshTicks);
            if (elapsed < 0 || elapsed >= ServerListAutoRefreshMilliseconds)
            {
                var ignored = RefreshServersAsync();
            }
        }

        private void EnsureServerListTimer()
        {
            lock (_serverListGate)
            {
                if (_serverListTimer != null)
                {
                    return;
                }

                _serverListTimer = new Timer(OnServerListTimerTick, null, ServerListTimerPeriodMilliseconds, ServerListTimerPeriodMilliseconds);
            }
        }

        private void OnServerListTimerTick(object state)
        {
            if (!IsLanSection)
            {
                return;
            }

            long elapsed = unchecked(Environment.TickCount - _lastServerRefreshTicks);
            if (elapsed < 0 || elapsed >= ServerListAutoRefreshMilliseconds)
            {
                var ignored = RefreshServersAsync();
            }
        }

        private void StopServerListTimer()
        {
            lock (_serverListGate)
            {
                if (_serverListTimer == null)
                {
                    return;
                }

                _serverListTimer.Dispose();
                _serverListTimer = null;
            }
        }

        private async Task AddCustomServerAsync()
        {
            string address = NewServerAddress.Trim();
            string validationError;
            if (!ServerAddressValidator.TryValidate(address, out validationError))
            {
                RunOnUi(() => SetError(validationError));
                return;
            }

            try
            {
                _customServerStore.Add(NewServerName, address);
            }
            catch (InvalidOperationException)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.DuplicateServer));
                return;
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
                return;
            }

            RunOnUi(() =>
            {
                NewServerName = string.Empty;
                NewServerAddress = string.Empty;
                IsAddingServer = false;
            });
            await RefreshServersAsync().ConfigureAwait(false);
        }

        private async Task RemoveCustomServerAsync(NetworkServerRow row)
        {
            if (row == null)
            {
                return;
            }

            _customServerStore.Remove(row.Host, row.Port);
            await RefreshServersAsync().ConfigureAwait(false);
        }

        private async Task JoinServerAsync(NetworkServerRow row)
        {
            if (row == null)
            {
                return;
            }

            RunOnUi(() => RefreshInstance());
            if (!HasSelectedInstance)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.NoInstanceSelected));
                return;
            }

            try
            {
                InstalledVersion instance = _selectedInstance;
                string filePath = ResolveServersDatPath(instance);
                string serverName = row.Name;
                string address = row.AddressDisplay;
                await Task.Run(() =>
                {
                    var service = new ServerListService();
                    ServerListDocument document = service.Load(filePath);
                    bool exists = false;
                    for (int i = 0; i < document.Servers.Count; i++)
                    {
                        if (string.Equals(document.Servers[i].Address, address, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists)
                    {
                        document.Add(ServerEntry.Create(serverName, address));
                        service.Save(filePath, document);
                    }
                }).ConfigureAwait(false);

                RunOnUi(() => SetStatus(StatusKind.ServerJoined));
                _ = ObserveLaunchAsync(_launchGame());
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
        }

        private static async Task ObserveLaunchAsync(Task launchTask)
        {
            try
            {
                await launchTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                MoonLauncher.Core.Logging.Log.Error("join server launch failed: " + ex);
            }
        }

        private string ResolveServersDatPath(InstalledVersion instance)
        {
            VersionLoader loader = ContentDirResolver.DetectLoader(_gameRepo, instance.Id, instance.Loader);
            string isolation = _isolation(instance);
            string gameDir = ContentDirs.GetGameDir(_gameRepo, instance.Id, loader, isolation);
            return System.IO.Path.Combine(gameDir, "servers.dat");
        }
    }

    public sealed class NetworkServerRow
    {
        internal NetworkServerRow(NetworkServerListItem item)
        {
            Seed = item.Seed;
            Status = item.Status;
        }

        internal NetworkServerSeed Seed { get; private set; }

        internal ServerPingResult Status { get; private set; }

        public string Name
        {
            get { return Seed.Name ?? string.Empty; }
        }

        public string Host
        {
            get { return Seed.Host ?? string.Empty; }
        }

        public int Port
        {
            get { return Seed.Port; }
        }

        public string AddressDisplay
        {
            get { return Seed.AddressDisplay; }
        }

        public bool IsCustom
        {
            get { return Seed.Source == NetworkServerSource.Custom; }
        }

        public bool IsOnline
        {
            get { return Status != null && Status.IsOnline; }
        }

        public bool HasGameplayText
        {
            get { return GameplayText.Length > 0; }
        }

        public string GameplayText
        {
            get
            {
                if (!string.IsNullOrEmpty(Seed.Category))
                {
                    return Seed.Category;
                }

                if (!string.IsNullOrEmpty(Seed.Description))
                {
                    return Seed.Description;
                }

                return IsOnline ? Status.Motd ?? string.Empty : string.Empty;
            }
        }

        public string VersionText
        {
            get { return IsOnline && !string.IsNullOrEmpty(Status.VersionName) ? Status.VersionName : "-"; }
        }

        public string PlayersText
        {
            get
            {
                return IsOnline
                    ? string.Format(System.Globalization.CultureInfo.CurrentCulture, L.MultiplayerUi.ServerListPlayersFormat, Status.OnlinePlayers, Status.MaxPlayers)
                    : L.MultiplayerUi.FriendOffline;
            }
        }

        public string LatencyText
        {
            get
            {
                return IsOnline
                    ? string.Format(System.Globalization.CultureInfo.CurrentCulture, L.MultiplayerUi.ServerListLatencyFormat, Status.LatencyMilliseconds)
                    : string.Empty;
            }
        }

        public bool HasLatency
        {
            get { return IsOnline; }
        }

        public string OnlineModeText
        {
            get
            {
                if (Seed.VerifiedOnlineMode.HasValue)
                {
                    return Seed.VerifiedOnlineMode.Value ? L.MultiplayerUi.ServerListOnlineModeVerified : L.MultiplayerUi.ServerListOnlineModeFree;
                }

                return L.MultiplayerUi.ServerListOnlineModeUnknown;
            }
        }

        public string SourceText
        {
            get { return IsCustom ? L.MultiplayerUi.ServerListSourceCustom : L.MultiplayerUi.ServerListSourceNetwork; }
        }
    }
}
