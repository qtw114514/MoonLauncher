using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;

namespace MoonLauncher.ViewModels.Multiplayer
{
    public sealed partial class MultiplayerViewModel
    {
        private readonly IScaffoldingP2pService _p2p;
        private readonly IScaffoldingModListExporter _modListExporter;
        private readonly IFilePickerService _filePicker;
        private readonly Func<InstalledVersion> _selectedVersion;
        private readonly Func<InstalledVersion, string> _isolation;
        private readonly Func<Task> _launchGame;
        private readonly Action<string> _corePathSelected;
        private readonly GameRepo _gameRepo;

        private InstalledVersion _selectedInstance;
        private bool _isCoreInstalled;
        private bool _isInstallingCore;
        private ScaffoldingSessionState _p2pState = ScaffoldingSessionState.Waiting;
        private long _p2pIndex = -1;
        private bool _copyRoomCodeWhenReady;
        private string _p2pRoomCode = string.Empty;
        private string _directConnectAddress = string.Empty;
        private string _p2pFailureDetail = string.Empty;
        private IList<ScaffoldingProfile> _roomProfiles = new List<ScaffoldingProfile>();
        private IList<ScaffoldingManifestItem> _receivedManifests = new List<ScaffoldingManifestItem>();

        public bool IsCoreInstalled
        {
            get { return _isCoreInstalled; }
            private set
            {
                if (_isCoreInstalled == value)
                {
                    return;
                }

                _isCoreInstalled = value;
                RaisePropertyChanged("IsCoreInstalled");
                RaiseCoreProperties();
                RaiseCommandStates();
            }
        }

        public string CoreTitleText
        {
            get { return IsCoreInstalled ? L.MultiplayerUi.CoreInstalledTitle : L.MultiplayerUi.CoreTitle; }
        }

        public string CoreActionText
        {
            get
            {
                if (_isInstallingCore)
                {
                    return L.MultiplayerUi.CoreDownloading;
                }

                return IsCoreInstalled ? L.MultiplayerUi.CoreInstalledAction : L.MultiplayerUi.CoreDownloadAction;
            }
        }

        public string P2pStatusText
        {
            get
            {
                switch (_p2pState)
                {
                    case ScaffoldingSessionState.HostScanning:
                        return L.MultiplayerUi.P2pScanning;
                    case ScaffoldingSessionState.HostStarting:
                        return L.MultiplayerUi.P2pStarting;
                    case ScaffoldingSessionState.HostOk:
                        return L.MultiplayerUi.P2pHostOk;
                    case ScaffoldingSessionState.GuestConnecting:
                        return L.MultiplayerUi.P2pGuestConnecting;
                    case ScaffoldingSessionState.GuestStarting:
                        return L.MultiplayerUi.P2pGuestStarting;
                    case ScaffoldingSessionState.GuestOk:
                        return L.MultiplayerUi.P2pGuestOk;
                    case ScaffoldingSessionState.Exception:
                        return L.MultiplayerUi.P2pException;
                    default:
                        return L.MultiplayerUi.P2pWaiting;
                }
            }
        }

        public string P2pScanHintText
        {
            get { return L.MultiplayerUi.P2pScanHint; }
        }

        public string P2pFailureDetail
        {
            get { return _p2pFailureDetail; }
            private set
            {
                string next = value ?? string.Empty;
                if (_p2pFailureDetail == next)
                {
                    return;
                }

                _p2pFailureDetail = next;
                RaisePropertyChanged("P2pFailureDetail");
                RaisePropertyChanged("HasP2pFailureDetail");
            }
        }

        public bool HasP2pFailureDetail
        {
            get { return !string.IsNullOrWhiteSpace(P2pFailureDetail); }
        }

        public string P2pRoomCode
        {
            get { return _p2pRoomCode; }
            private set
            {
                string next = value ?? string.Empty;
                if (_p2pRoomCode == next)
                {
                    return;
                }

                _p2pRoomCode = next;
                RaisePropertyChanged("P2pRoomCode");
                RaisePropertyChanged("HasP2pRoomCode");
                RaisePropertyChanged("CopyInviteLabel");
                RaiseCommandStates();
            }
        }

        public bool HasP2pRoomCode
        {
            get { return !string.IsNullOrWhiteSpace(P2pRoomCode); }
        }

        public string DirectConnectAddress
        {
            get { return _directConnectAddress; }
            private set
            {
                string next = value ?? string.Empty;
                if (_directConnectAddress == next)
                {
                    return;
                }

                _directConnectAddress = next;
                RaisePropertyChanged("DirectConnectAddress");
                RaisePropertyChanged("HasDirectConnectAddress");
            }
        }

        public bool HasDirectConnectAddress
        {
            get { return !string.IsNullOrWhiteSpace(DirectConnectAddress); }
        }

        public IList<ScaffoldingProfile> RoomProfiles
        {
            get { return _roomProfiles; }
            private set
            {
                _roomProfiles = value ?? new List<ScaffoldingProfile>();
                RaisePropertyChanged("RoomProfiles");
                RaisePropertyChanged("HasRoomProfiles");
            }
        }

        public bool HasRoomProfiles
        {
            get { return RoomProfiles.Count > 0; }
        }

        public IList<ScaffoldingManifestItem> ReceivedManifests
        {
            get { return _receivedManifests; }
            private set
            {
                _receivedManifests = value ?? new List<ScaffoldingManifestItem>();
                RaisePropertyChanged("ReceivedManifests");
                RaisePropertyChanged("HasReceivedManifests");
            }
        }

        public bool HasReceivedManifests
        {
            get { return ReceivedManifests.Count > 0; }
        }

        public string SelectedInstanceName
        {
            get { return _selectedInstance == null ? L.MultiplayerUi.NoInstanceSelected : _selectedInstance.Id ?? string.Empty; }
        }

        public bool HasSelectedInstance
        {
            get { return _selectedInstance != null; }
        }

        public bool IsP2pSessionActive
        {
            get { return IsP2pHost || IsP2pGuest; }
        }

        public bool IsP2pHost
        {
            get
            {
                return _p2pState == ScaffoldingSessionState.HostScanning
                    || _p2pState == ScaffoldingSessionState.HostStarting
                    || _p2pState == ScaffoldingSessionState.HostOk;
            }
        }

        public bool IsP2pGuest
        {
            get
            {
                return _p2pState == ScaffoldingSessionState.GuestConnecting
                    || _p2pState == ScaffoldingSessionState.GuestStarting
                    || _p2pState == ScaffoldingSessionState.GuestOk;
            }
        }

        public bool IsP2pWaiting
        {
            get { return !IsP2pHost && !IsP2pGuest; }
        }

        public void RefreshInstance()
        {
            InstalledVersion selected = _selectedVersion();
            if (ReferenceEquals(_selectedInstance, selected))
            {
                return;
            }

            _selectedInstance = selected;
            RaisePropertyChanged("SelectedInstanceName");
            RaisePropertyChanged("HasSelectedInstance");
            RaiseCommandStates();
        }

        internal void ApplyP2pState(ScaffoldingStateSnapshot snapshot)
        {
            if (snapshot == null || snapshot.Index <= _p2pIndex)
            {
                return;
            }

            _p2pIndex = snapshot.Index;
            _p2pState = snapshot.State;
            if (_p2pState == ScaffoldingSessionState.Waiting)
            {
                _copyRoomCodeWhenReady = false;
                ClearP2pDetails();
            }
            else
            {
                RoomProfiles = snapshot.Profiles == null
                    ? new List<ScaffoldingProfile>()
                    : new List<ScaffoldingProfile>(snapshot.Profiles);

                if (_p2pState == ScaffoldingSessionState.HostOk)
                {
                    P2pRoomCode = snapshot.RoomCode;
                    ReceivedManifests = ConvertManifests(snapshot.Manifests, RoomProfiles);
                    if (_copyRoomCodeWhenReady && !string.IsNullOrWhiteSpace(P2pRoomCode))
                    {
                        _copyRoomCodeWhenReady = false;
                        CopyText(P2pRoomCode, L.MultiplayerUi.CopyRoomCode, L.MultiplayerUi.RoomCodeCopied);
                    }
                }
                else if (_p2pState == ScaffoldingSessionState.HostStarting)
                {
                    P2pRoomCode = snapshot.RoomCode;
                }

                if (_p2pState == ScaffoldingSessionState.GuestOk)
                {
                    DirectConnectAddress = snapshot.DirectConnectAddress;
                }

                if (_p2pState == ScaffoldingSessionState.Exception)
                {
                    P2pRoomCode = string.Empty;
                    DirectConnectAddress = string.Empty;
                    string failureDetail = MapP2pFailureDetail(snapshot.FailureKind);
                    P2pFailureDetail = failureDetail;
                    SetError(failureDetail);
                }
                else
                {
                    P2pFailureDetail = string.Empty;
                    if (_p2pState == ScaffoldingSessionState.HostOk)
                    {
                        SetStatus(StatusKind.Ready);
                    }
                }
            }

            RaiseP2pStateProperties();
        }

        public void Dispose()
        {
            if (_friendsTimer != null)
            {
                _friendsTimer.Dispose();
                _friendsTimer = null;
            }

            _p2p.StateChanged -= OnP2pStateChanged;
            _accounts.Store.Changed -= OnAccountsChanged;
            if (_settings != null)
            {
                _settings.Changed -= OnInviteSettingsChanged;
            }

            _presence.Dispose();
            StopServerListTimer();
        }

        private void OnP2pStateChanged(ScaffoldingStateSnapshot snapshot)
        {
            _dispatcher.Post(() => ApplyP2pState(snapshot));
        }

        internal async Task InstallCoreAsync()
        {
            if (IsBusy || IsCoreInstalled)
            {
                return;
            }

            RunOnUi(() =>
            {
                IsBusy = true;
                _isInstallingCore = true;
                RaiseCoreProperties();
            });
            try
            {
                await _p2p.InstallAsync(CancellationToken.None).ConfigureAwait(false);
                bool installed = _p2p.IsInstalled;
                RunOnUi(() =>
                {
                    IsCoreInstalled = installed;
                    if (installed)
                    {
                        SetStatus(StatusKind.Ready);
                    }
                });
            }
            catch (MultiplayerException ex) when (ex.Error == MultiplayerError.Unsupported)
            {
                await PickCoreBinaryAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
                bool pickFile = await _dialogs.ShowRetryAsync(
                    L.MultiplayerUi.CoreDownloadFailedTitle,
                    string.Format(L.MultiplayerUi.CoreDownloadFailedMessage, ex.Message),
                    L.MultiplayerUi.CoreSelectFile).ConfigureAwait(false);
                if (!pickFile)
                {
                    return;
                }

                string picked = await _filePicker.PickFileAsync(L.MultiplayerUi.CoreFileFilter).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    if (!string.IsNullOrWhiteSpace(picked))
                    {
                        _corePathSelected(picked);
                        IsCoreInstalled = _p2p.IsInstalled;
                        if (IsCoreInstalled)
                        {
                            SetStatus(StatusKind.Ready);
                        }
                        else
                        {
                            SetError(ex.Message);
                        }
                    }
                    else
                    {
                        SetError(ex.Message);
                    }
                });
            }
            finally
            {
                RunOnUi(() =>
                {
                    _isInstallingCore = false;
                    RaiseCoreProperties();
                    IsBusy = false;
                });
            }
        }

        private async Task PickCoreBinaryAsync()
        {
            string path = await _filePicker.PickFileAsync(L.MultiplayerUi.CoreFileFilter).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(path))
            {
                RunOnUi(() =>
                {
                    _corePathSelected(path);
                    IsCoreInstalled = _p2p.IsInstalled;
                    if (IsCoreInstalled)
                    {
                        SetStatus(StatusKind.Ready);
                    }
                    else
                    {
                        SetError(L.Multiplayer.CoreBinaryInvalid);
                        _notifications.Show(L.MultiplayerUi.CoreDownloadFailedTitle, L.Multiplayer.CoreBinaryInvalid);
                    }
                });
            }
        }

        private async Task LaunchGameAsync()
        {
            RunOnUi(() => RefreshInstance());
            if (!HasSelectedInstance)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.NoInstanceSelected));
                return;
            }

            try
            {
                await _launchGame().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
        }

        private async Task CreateP2pRoomAsync()
        {
            RunOnUi(() => RefreshInstance());
            if (!HasSelectedInstance)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.NoInstanceSelected));
                return;
            }

            if (!IsCoreInstalled || IsP2pSessionActive || IsBusy)
            {
                return;
            }

            string accountName = string.IsNullOrWhiteSpace(AccountName) ? "Player" : AccountName;
            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.CreatingRoom);
                _copyRoomCodeWhenReady = true;
            });
            AppendLog(L.MultiplayerUi.LogCreating);
            try
            {
                await _p2p.CreateRoomAsync(accountName, CancellationToken.None).ConfigureAwait(false);
                ScaffoldingStateSnapshot state = _p2p.CurrentState;
                RunOnUi(() =>
                {
                    ApplyP2pState(state);
                    if (IsP2pHost && _p2pState != ScaffoldingSessionState.HostOk)
                    {
                        SetStatus(StatusKind.CreatingRoom);
                    }
                });
            }
            catch (Exception ex)
            {
                RunOnUi(() =>
                {
                    _copyRoomCodeWhenReady = false;
                    SetError(ex.Message);
                });
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private async Task JoinP2pRoomAsync()
        {
            RunOnUi(() => RefreshInstance());
            if (!HasSelectedInstance)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.NoInstanceSelected));
                return;
            }

            if (string.IsNullOrWhiteSpace(ActivationUri))
            {
                RunOnUi(() => SetError(L.MultiplayerUi.InvalidInvite));
                return;
            }

            if (!IsCoreInstalled || IsP2pSessionActive || IsBusy)
            {
                return;
            }

            string invite = ActivationUri.Trim();
            string accountName = string.IsNullOrWhiteSpace(AccountName) ? "Player" : AccountName;
            InstalledVersion instance = _selectedInstance;
            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.Accepting);
            });
            try
            {
                ScaffoldingModListPayload payload = _modListExporter.Export(_gameRepo, instance, _isolation(instance));
                AppendLog(L.MultiplayerUi.LogManifestExported);
                await _p2p.JoinRoomAsync(invite, accountName, payload, CancellationToken.None).ConfigureAwait(false);
                ScaffoldingStateSnapshot state = _p2p.CurrentState;
                RunOnUi(() =>
                {
                    ApplyP2pState(state);
                    SetStatus(StatusKind.Ready);
                });
                AppendLog(L.MultiplayerUi.LogP2pJoinRequested);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private async Task CloseP2pRoomAsync()
        {
            if (!IsP2pSessionActive || IsBusy)
            {
                return;
            }

            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.Closing);
            });
            AppendLog(L.MultiplayerUi.LogClosing);
            try
            {
                await _p2p.CloseRoomAsync(CancellationToken.None).ConfigureAwait(false);
                ScaffoldingStateSnapshot state = _p2p.CurrentState;
                RunOnUi(() =>
                {
                    ApplyP2pState(state);
                    SetStatus(StatusKind.RoomClosed);
                });
                AppendLog(L.MultiplayerUi.LogClosed);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private void ClearP2pDetails()
        {
            P2pRoomCode = string.Empty;
            DirectConnectAddress = string.Empty;
            P2pFailureDetail = string.Empty;
            RoomProfiles = new List<ScaffoldingProfile>();
            ReceivedManifests = new List<ScaffoldingManifestItem>();
        }

        private static string MapP2pFailureDetail(ScaffoldingFailureKind failureKind)
        {
            switch (failureKind)
            {
                case ScaffoldingFailureKind.MinecraftServerLost:
                    return L.MultiplayerUi.P2pFailureWorldClosed;
                case ScaffoldingFailureKind.HostUnreachable:
                case ScaffoldingFailureKind.HostDisconnected:
                    return L.MultiplayerUi.P2pFailureHostUnreachable;
                default:
                    return L.MultiplayerUi.P2pFailureNetwork;
            }
        }

        private void RaiseP2pStateProperties()
        {
            RaisePropertyChanged("P2pStatusText");
            RaisePropertyChanged("IsP2pSessionActive");
            RaisePropertyChanged("IsP2pHost");
            RaisePropertyChanged("IsP2pGuest");
            RaisePropertyChanged("IsP2pWaiting");
            RaiseCommandStates();
        }

        private void RaiseCoreProperties()
        {
            RaisePropertyChanged("CoreTitleText");
            RaisePropertyChanged("CoreActionText");
        }

        private static IList<ScaffoldingManifestItem> ConvertManifests(
            IList<ScaffoldingManifestRecord> manifests,
            IList<ScaffoldingProfile> profiles)
        {
            var items = new List<ScaffoldingManifestItem>();
            if (manifests == null)
            {
                return items;
            }

            for (int i = 0; i < manifests.Count; i++)
            {
                ScaffoldingManifestRecord manifest = manifests[i];
                string playerName = manifest.MachineId ?? string.Empty;
                for (int j = 0; j < profiles.Count; j++)
                {
                    if (string.Equals(profiles[j].MachineId, manifest.MachineId, StringComparison.Ordinal))
                    {
                        playerName = profiles[j].Name ?? string.Empty;
                        break;
                    }
                }

                items.Add(new ScaffoldingManifestItem(
                    playerName,
                    manifest.MachineId,
                    manifest.UserId,
                    manifest.FileName,
                    manifest.Sha256,
                    FormatReceivedAt(manifest.ReceivedAt),
                    manifest.SavedFile));
            }

            return items;
        }

        private static string FormatReceivedAt(long receivedAt)
        {
            try
            {
                return DateTimeOffset.FromUnixTimeSeconds(receivedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch (ArgumentOutOfRangeException)
            {
                return string.Empty;
            }
        }
    }
}
