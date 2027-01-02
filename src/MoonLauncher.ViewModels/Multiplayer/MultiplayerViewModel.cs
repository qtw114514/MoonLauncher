using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Core.Servers;
using MoonLauncher.ViewModels.Ui;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Multiplayer
{
    public sealed partial class MultiplayerViewModel : LocalizedViewModelBase, ISectionAwareViewModel, IDisposable
    {
        private const int ConnectionLogCharacterLimit = 131072;

        private readonly IUiDispatcher _dispatcher;
        private readonly AccountService _accounts;
        private readonly MultiplayerBackendSelector _backendSelector;
        private readonly IClipboardService _clipboard;
        private readonly IDialogService _dialogs;
        private readonly INotificationService _notifications;
        private readonly IShellService _shell;
        private readonly TailTextBuffer _connectionLogBuffer = new TailTextBuffer(ConnectionLogCharacterLimit);

        private readonly FriendStore _friendStore = new FriendStore();
        private readonly CoreSettings _settings;
        private readonly IXboxLiveFriendService _xboxFriends;
        private readonly IXboxLivePresenceRegistrar _presence;
        private string _inviteHandleId = string.Empty;
        private string _inviteHandleInput = string.Empty;
        private IAccount _currentAccount;
        private IMultiplayerBackend _backend;
        private IList<Friend> _friends = new List<Friend>();
        private IList<FriendRequest> _friendRequests = new List<FriendRequest>();
        private IList<Friend> _filteredFriends = new List<Friend>();
        private Friend _selectedFriend;
        private string _friendSearchText = string.Empty;
        private string _newFriendGamertag = string.Empty;
        private string _newFriendXuid = string.Empty;
        private bool _isAddingFriend;
        private Room _currentRoom;
        private MultiplayerInvite _lastInvite;
        private MultiplayerInvite _pendingInvite;
        private string _inviteUri = string.Empty;
        private string _activationUri = string.Empty;
        private string _sessionName = string.Empty;
        private string _roomCode = string.Empty;
        private string _virtualAddress = string.Empty;
        private int _port = 25565;
        private string _worldName = string.Empty;
        private RoomJoinRestriction _joinRestriction = RoomJoinRestriction.Followed;
        private string _connectionId = string.Empty;
        private string _subscriptionId = string.Empty;
        private string _selectedSection = MultiplayerSection.Taoware;
        private string _connectionLogText = string.Empty;
        private bool _isConnectionLogExpanded;
        private bool _isBusy;
        private StatusKind _statusKind;
        private string _errorMessage = string.Empty;

        public MultiplayerViewModel(
            IUiDispatcher dispatcher,
            AccountService accounts,
            MultiplayerBackendSelector backendSelector,
            IClipboardService clipboard,
            IDialogService dialogs,
            INotificationService notifications,
            IShellService shell,
            IFilePickerService filePicker,
            IScaffoldingP2pService p2p,
            IScaffoldingModListExporter modListExporter,
            Func<InstalledVersion> selectedVersion,
            Func<InstalledVersion, string> isolation,
            Func<Task> launchGame,
            Action<string> corePathSelected,
            GameRepo gameRepo,
            CoreSettings settings = null,
            IXboxLiveFriendService xboxFriends = null,
            IXboxLivePresenceRegistrar presence = null)
            : base(dispatcher)
        {
            if (accounts == null)
            {
                throw new ArgumentNullException("accounts");
            }

            if (backendSelector == null)
            {
                throw new ArgumentNullException("backendSelector");
            }

            if (clipboard == null)
            {
                throw new ArgumentNullException("clipboard");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            if (notifications == null)
            {
                throw new ArgumentNullException("notifications");
            }

            if (shell == null)
            {
                throw new ArgumentNullException("shell");
            }

            if (filePicker == null)
            {
                throw new ArgumentNullException("filePicker");
            }

            if (p2p == null)
            {
                throw new ArgumentNullException("p2p");
            }

            if (modListExporter == null)
            {
                throw new ArgumentNullException("modListExporter");
            }

            if (selectedVersion == null)
            {
                throw new ArgumentNullException("selectedVersion");
            }

            if (isolation == null)
            {
                throw new ArgumentNullException("isolation");
            }

            if (launchGame == null)
            {
                throw new ArgumentNullException("launchGame");
            }

            if (corePathSelected == null)
            {
                throw new ArgumentNullException("corePathSelected");
            }

            if (gameRepo == null)
            {
                throw new ArgumentNullException("gameRepo");
            }

            _dispatcher = dispatcher;
            _accounts = accounts;
            _backendSelector = backendSelector;
            _clipboard = clipboard;
            _dialogs = dialogs;
            _notifications = notifications;
            _shell = shell;
            _filePicker = filePicker;
            _p2p = p2p;
            _modListExporter = modListExporter;
            _selectedVersion = selectedVersion;
            _isolation = isolation;
            _launchGame = launchGame;
            _corePathSelected = corePathSelected;
            _gameRepo = gameRepo;
            _customServerStore = new CustomServerStore();
            _serverListService = new NetworkServerListService(null, _customServerStore, null);
            _settings = settings;
            _xboxFriends = xboxFriends ?? new XboxLiveFriendService(new NetHttpClient());
            _presence = presence ?? NullXboxLivePresenceRegistrar.Instance;
            if (_settings != null)
            {
                _settings.Changed += OnInviteSettingsChanged;
            }

            JoinRestrictions = new List<RoomJoinRestriction>
            {
                RoomJoinRestriction.Followed,
                RoomJoinRestriction.Local,
            };

            InitializeCommand = new AsyncRelayCommand(InitializeAsync, () => !IsBusy);
            LoadFriendsCommand = new AsyncRelayCommand(LoadFriendsAsync, () => !IsBusy);
            AddFriendCommand = new AsyncRelayCommand(AddFriendAsync, () => CanAddFriend);
            RemoveFriendCommand = new AsyncRelayCommand(parameter => RemoveFriendAsync(parameter as Friend), parameter => CanManageFriends);
            ToggleAddFriendCommand = new RelayCommand(() => IsAddingFriend = !IsAddingFriend, null);
            CreateRoomCommand = new AsyncRelayCommand(CreateP2pRoomAsync, () => CanCreateRoom);
            InviteFriendCommand = new AsyncRelayCommand(parameter => InviteFriendAsync(parameter as Friend), parameter => CanInviteFriends && (parameter == null || (parameter is Friend friendParam && friendParam.CanInvite)));
            AcceptInviteCommand = new AsyncRelayCommand(parameter => AcceptInviteAsync(parameter as MultiplayerInvite ?? PendingInvite), parameter => CanAcceptInvite);
            ActivateInviteCommand = new AsyncRelayCommand(ActivateInviteAsync, () => CanActivateInvite);
            CloseRoomCommand = new AsyncRelayCommand(CloseRoomAsync, () => CanCloseRoom);
            RegisterProtocolCommand = new AsyncRelayCommand(RegisterProtocolAsync, () => !IsBusy);
            InstallCoreCommand = new AsyncRelayCommand(InstallCoreAsync, () => !IsBusy && !IsCoreInstalled);
            ConfigureCoreCommand = new AsyncRelayCommand(OpenMultiplayerSettingsAsync, () => !IsBusy);
            AcceptFriendRequestCommand = new AsyncRelayCommand(parameter => RespondFriendRequestAsync(parameter as FriendRequest, true), parameter => !IsBusy);
            DeclineFriendRequestCommand = new AsyncRelayCommand(parameter => RespondFriendRequestAsync(parameter as FriendRequest, false), parameter => !IsBusy);
            LaunchGameCommand = new AsyncRelayCommand(LaunchGameAsync, () => !IsBusy && HasSelectedInstance);
            CopyInviteCommand = new RelayCommand(CopyInvite, () => CanCopyInvite);
            CopyOwnFriendCodeCommand = new RelayCommand(CopyOwnFriendCode, () => HasOwnFriendCode);
            CopyInviteHandleCommand = new RelayCommand(CopyInviteHandle, () => HasInviteHandleId);
            PullInviteCommand = new AsyncRelayCommand(PullInviteAsync, () => CanPullInvite);
            ToggleConnectionLogCommand = new RelayCommand(() => IsConnectionLogExpanded = !IsConnectionLogExpanded, null);
            SelectSectionCommand = new RelayCommand(parameter => SelectSection(parameter as string), null);
            RefreshServersCommand = new AsyncRelayCommand(RefreshServersAsync, () => !IsRefreshingServers);
            AddCustomServerCommand = new AsyncRelayCommand(AddCustomServerAsync, () => CanAddCustomServer);
            RemoveCustomServerCommand = new AsyncRelayCommand(parameter => RemoveCustomServerAsync(parameter as NetworkServerRow), parameter => !IsBusy);
            JoinServerCommand = new AsyncRelayCommand(parameter => JoinServerAsync(parameter as NetworkServerRow), null);
            ToggleAddServerCommand = new RelayCommand(() => IsAddingServer = !IsAddingServer, null);
            CopyServerAddressCommand = new RelayCommand(parameter => CopyServerAddress(parameter as NetworkServerRow), null);
            OpenServerDetailCommand = new RelayCommand(parameter => OpenServerDetail(parameter as NetworkServerRow), null);

            IsCoreInstalled = _p2p.IsInstalled;
            ApplyP2pState(_p2p.CurrentState);
            _p2p.StateChanged += OnP2pStateChanged;
            RefreshInstance();
            RefreshAccount();
            _accounts.Store.Changed += OnAccountsChanged;
            _friendsTimer = new Timer(OnFriendsTimerTick, null, FriendsAutoRefreshMilliseconds, FriendsAutoRefreshMilliseconds);
        }

        public AsyncRelayCommand InitializeCommand { get; private set; }
        public AsyncRelayCommand LoadFriendsCommand { get; private set; }
        public AsyncRelayCommand AddFriendCommand { get; private set; }
        public AsyncRelayCommand RemoveFriendCommand { get; private set; }
        public RelayCommand ToggleAddFriendCommand { get; private set; }
        public AsyncRelayCommand CreateRoomCommand { get; private set; }
        public AsyncRelayCommand InviteFriendCommand { get; private set; }
        public AsyncRelayCommand AcceptInviteCommand { get; private set; }
        public AsyncRelayCommand ActivateInviteCommand { get; private set; }
        public AsyncRelayCommand CloseRoomCommand { get; private set; }
        public AsyncRelayCommand RegisterProtocolCommand { get; private set; }
        public AsyncRelayCommand InstallCoreCommand { get; private set; }
        public AsyncRelayCommand ConfigureCoreCommand { get; private set; }
        public AsyncRelayCommand AcceptFriendRequestCommand { get; private set; }
        public AsyncRelayCommand DeclineFriendRequestCommand { get; private set; }
        public AsyncRelayCommand LaunchGameCommand { get; private set; }
        public RelayCommand CopyInviteCommand { get; private set; }
        public RelayCommand CopyOwnFriendCodeCommand { get; private set; }
        public RelayCommand CopyInviteHandleCommand { get; private set; }

        public string OwnFriendCode
        {
            get
            {
                var microsoft = CurrentAccount as MicrosoftAccount;
                return microsoft == null || string.IsNullOrWhiteSpace(microsoft.UserName) ? string.Empty : microsoft.UserName.Trim();
            }
        }

        public bool HasOwnFriendCode
        {
            get { return OwnFriendCode.Length > 0; }
        }
        public AsyncRelayCommand PullInviteCommand { get; private set; }
        public RelayCommand ToggleConnectionLogCommand { get; private set; }
        public RelayCommand SelectSectionCommand { get; private set; }
        public AsyncRelayCommand RefreshServersCommand { get; private set; }
        public AsyncRelayCommand AddCustomServerCommand { get; private set; }
        public AsyncRelayCommand RemoveCustomServerCommand { get; private set; }
        public AsyncRelayCommand JoinServerCommand { get; private set; }
        public RelayCommand ToggleAddServerCommand { get; private set; }

        public IAccount CurrentAccount
        {
            get { return _currentAccount; }
            private set
            {
                if (ReferenceEquals(_currentAccount, value))
                {
                    return;
                }

                _currentAccount = value;
                RaisePropertyChanged("CurrentAccount");
                RaisePropertyChanged("AccountName");
                RaisePropertyChanged("HasAccount");
                RaisePropertyChanged("IsXboxAccount");
                RaisePropertyChanged("OwnFriendCode");
                RaisePropertyChanged("HasOwnFriendCode");
                RaisePropertyChanged("IsXboxInviteConfigMissing");
                RaisePropertyChanged("EmptyFriendsText");
                RaisePropertyChanged("CanAddXboxFriend");
                RaisePropertyChanged("CanAddFriend");
                RaiseCommandStates();
            }
        }

        public bool IsXboxAccount
        {
            get
            {
                var microsoft = CurrentAccount as MicrosoftAccount;
                return microsoft != null && !string.IsNullOrWhiteSpace(microsoft.RefreshToken);
            }
        }

        public string EmptyFriendsText
        {
            get { return IsXboxAccount ? L.MultiplayerUi.EmptyFriends : L.MultiplayerUi.XboxFriendsRequireMicrosoft; }
        }

        public string AccountName
        {
            get { return CurrentAccount == null ? string.Empty : CurrentAccount.UserName ?? string.Empty; }
        }

        public bool HasAccount
        {
            get { return CurrentAccount != null; }
        }

        public IMultiplayerBackend Backend
        {
            get { return _backend; }
            private set
            {
                if (ReferenceEquals(_backend, value))
                {
                    return;
                }

                _backend = value;
                RaisePropertyChanged("Backend");
                RaisePropertyChanged("BackendKind");
                RaisePropertyChanged("BackendType");
                RaisePropertyChanged("BackendDisplayName");
                RaisePropertyChanged("BackendStatusText");
                RaisePropertyChanged("HasBackend");
                RaisePropertyChanged("IsXboxLiveBackend");
                RaisePropertyChanged("IsFriendTunnelBackend");
                RaisePropertyChanged("CanManageFriends");
                RaiseCommandStates();
            }
        }

        public MultiplayerBackendKind? BackendKind
        {
            get { return Backend == null ? (MultiplayerBackendKind?)null : Backend.Kind; }
        }

        public string BackendType
        {
            get { return BackendKind.HasValue ? BackendKind.Value.ToString() : string.Empty; }
        }

        public string BackendDisplayName
        {
            get
            {
                if (!BackendKind.HasValue)
                {
                    return L.MultiplayerUi.BackendUnavailable;
                }

                return BackendKind.Value == MultiplayerBackendKind.XboxLive
                    ? L.MultiplayerUi.BackendXboxLive
                    : L.MultiplayerUi.BackendFriendTunnel;
            }
        }

        public string BackendStatusText
        {
            get { return HasAccount ? BackendDisplayName : L.MultiplayerUi.NoAccount; }
        }

        public bool HasBackend
        {
            get { return Backend != null; }
        }

        public bool IsXboxLiveBackend
        {
            get { return BackendKind == MultiplayerBackendKind.XboxLive; }
        }

        public bool IsFriendTunnelBackend
        {
            get { return BackendKind == MultiplayerBackendKind.FriendTunnel; }
        }

        public IList<Friend> Friends
        {
            get { return _friends; }
            private set
            {
                _friends = value ?? new List<Friend>();
                RaisePropertyChanged("Friends");
                RaisePropertyChanged("HasFriends");
                RaisePropertyChanged("ShowEmptyFriendsText");
                RaisePropertyChanged("FriendsSummaryText");
                RefreshFilteredFriends();
            }
        }

        public bool HasFriends
        {
            get { return Friends.Count > 0; }
        }

        public bool ShowEmptyFriendsText
        {
            get { return !HasFriends && !HasFriendRequests && !HasError; }
        }

        public IList<FriendRequest> FriendRequests
        {
            get { return _friendRequests; }
            private set
            {
                _friendRequests = value ?? new List<FriendRequest>();
                RaisePropertyChanged("FriendRequests");
                RaisePropertyChanged("HasFriendRequests");
                RaisePropertyChanged("ShowEmptyFriendsText");
                RaisePropertyChanged("FriendRequestsTitle");
            }
        }

        public bool HasFriendRequests
        {
            get { return FriendRequests.Count > 0; }
        }

        public string FriendRequestsTitle
        {
            get { return string.Format(L.MultiplayerUi.FriendRequestsTitle, FriendRequests.Count); }
        }

        public Action OpenMultiplayerSettingsRequested { get; set; }

        public IList<Friend> FilteredFriends
        {
            get { return _filteredFriends; }
        }

        public bool HasFilteredFriends
        {
            get { return _filteredFriends.Count > 0; }
        }

        public bool ShowsFriendSearchEmpty
        {
            get { return HasFriends && !HasFilteredFriends; }
        }

        public string FriendSearchText
        {
            get { return _friendSearchText; }
            set
            {
                if (_friendSearchText == (value ?? string.Empty))
                {
                    return;
                }

                _friendSearchText = value ?? string.Empty;
                RaisePropertyChanged("FriendSearchText");
                RefreshFilteredFriends();
            }
        }

        public bool CanManageFriends
        {
            get { return false; }
        }

        public bool CanAddXboxFriend
        {
            get { return IsXboxAccount; }
        }

        public string InviteHandleId
        {
            get { return _inviteHandleId; }
            private set
            {
                string next = value ?? string.Empty;
                if (_inviteHandleId == next)
                {
                    return;
                }

                _inviteHandleId = next;
                RaisePropertyChanged("InviteHandleId");
                RaisePropertyChanged("HasInviteHandleId");
                RaiseCommandStates();
            }
        }

        public bool HasInviteHandleId
        {
            get { return _inviteHandleId.Length > 0; }
        }

        public string InviteHandleInput
        {
            get { return _inviteHandleInput; }
            set
            {
                string next = value ?? string.Empty;
                if (_inviteHandleInput == next)
                {
                    return;
                }

                _inviteHandleInput = next;
                RaisePropertyChanged("InviteHandleInput");
                PullInviteCommand.RaiseCanExecuteChanged();
            }
        }

        public bool CanPullInvite
        {
            get { return !IsBusy && IsXboxAccount && !string.IsNullOrWhiteSpace(InviteHandleInput); }
        }

        public bool IsXboxInviteConfigValid
        {
            get { return XboxInviteConfig.Load(_settings).IsValid; }
        }

        public bool IsXboxInviteConfigMissing
        {
            get { return !XboxInviteConfig.Load(_settings).IsValid; }
        }

        private void OnInviteSettingsChanged(string key)
        {
            _dispatcher.Post(() =>
            {
                RaisePropertyChanged("IsXboxInviteConfigValid");
                RaisePropertyChanged("IsXboxInviteConfigMissing");
                RaiseCommandStates();
                if (key == null || key == XboxInviteConfig.ScidSettingKey || key == XboxInviteConfig.TemplateNameSettingKey || key == XboxInviteConfig.TitleIdSettingKey)
                {
                    _ = LoadFriendsAsync();
                }
            });
        }

        private sealed class NullXboxLivePresenceRegistrar : IXboxLivePresenceRegistrar
        {
            internal static readonly NullXboxLivePresenceRegistrar Instance = new NullXboxLivePresenceRegistrar();

            public Task UpdateAsync(MicrosoftAccount account, XboxInviteConfig config, bool enabled, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task StopAsync(CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public void Dispose()
            {
            }
        }

        public bool IsAddingFriend
        {
            get { return _isAddingFriend; }
            set
            {
                if (_isAddingFriend == value)
                {
                    return;
                }

                _isAddingFriend = value;
                RaisePropertyChanged("IsAddingFriend");
            }
        }

        public string NewFriendGamertag
        {
            get { return _newFriendGamertag; }
            set
            {
                string next = value ?? string.Empty;
                if (_newFriendGamertag == next)
                {
                    return;
                }

                _newFriendGamertag = next;
                RaisePropertyChanged("NewFriendGamertag");
                AddFriendCommand.RaiseCanExecuteChanged();
            }
        }

        public string NewFriendXuid
        {
            get { return _newFriendXuid; }
            set { SetInput(ref _newFriendXuid, value, "NewFriendXuid"); }
        }

        public bool CanAddFriend
        {
            get { return !IsBusy && CanAddXboxFriend && !string.IsNullOrWhiteSpace(NewFriendGamertag); }
        }

        public Friend SelectedFriend
        {
            get { return _selectedFriend; }
            set
            {
                if (ReferenceEquals(_selectedFriend, value))
                {
                    return;
                }

                _selectedFriend = value;
                RaisePropertyChanged("SelectedFriend");
            }
        }

        public Room CurrentRoom
        {
            get { return _currentRoom; }
            private set
            {
                if (ReferenceEquals(_currentRoom, value))
                {
                    return;
                }

                _currentRoom = value;
                RaisePropertyChanged("CurrentRoom");
                RaisePropertyChanged("HasRoom");
                RaiseCommandStates();
            }
        }

        public bool HasRoom
        {
            get { return CurrentRoom != null; }
        }

        public MultiplayerInvite LastInvite
        {
            get { return _lastInvite; }
            private set
            {
                _lastInvite = value;
                RaisePropertyChanged("LastInvite");
            }
        }

        public MultiplayerInvite PendingInvite
        {
            get { return _pendingInvite; }
            private set
            {
                _pendingInvite = value;
                RaisePropertyChanged("PendingInvite");
                RaiseCommandStates();
            }
        }

        public string InviteUri
        {
            get { return _inviteUri; }
            private set
            {
                _inviteUri = value ?? string.Empty;
                RaisePropertyChanged("InviteUri");
                RaisePropertyChanged("HasInviteUri");
                RaiseCommandStates();
            }
        }

        public bool HasInviteUri
        {
            get { return InviteUri.Length > 0; }
        }

        public string ActivationUri
        {
            get { return _activationUri; }
            set
            {
                string next = value ?? string.Empty;
                if (_activationUri == next)
                {
                    return;
                }

                _activationUri = next;
                RaisePropertyChanged("ActivationUri");
                RaiseCommandStates();
            }
        }

        public string SessionName
        {
            get { return _sessionName; }
            set { SetInput(ref _sessionName, value, "SessionName"); }
        }

        public string RoomCode
        {
            get { return _roomCode; }
            set { SetInput(ref _roomCode, value, "RoomCode"); }
        }

        public string VirtualAddress
        {
            get { return _virtualAddress; }
            set { SetInput(ref _virtualAddress, value, "VirtualAddress"); }
        }

        public int Port
        {
            get { return _port; }
            set
            {
                if (_port == value)
                {
                    return;
                }

                _port = value;
                RaisePropertyChanged("Port");
            }
        }

        public string WorldName
        {
            get { return _worldName; }
            set { SetInput(ref _worldName, value, "WorldName"); }
        }

        public RoomJoinRestriction JoinRestriction
        {
            get { return _joinRestriction; }
            set
            {
                if (_joinRestriction == value)
                {
                    return;
                }

                _joinRestriction = value;
                RaisePropertyChanged("JoinRestriction");
            }
        }

        public IList<RoomJoinRestriction> JoinRestrictions { get; private set; }

        public string ConnectionId
        {
            get { return _connectionId; }
            set { SetInput(ref _connectionId, value, "ConnectionId"); }
        }

        public string SubscriptionId
        {
            get { return _subscriptionId; }
            set { SetInput(ref _subscriptionId, value, "SubscriptionId"); }
        }

        public string SelectedSection
        {
            get { return _selectedSection; }
            private set
            {
                if (_selectedSection == value)
                {
                    return;
                }

                _selectedSection = value;
                RaisePropertyChanged("SelectedSection");
                RaiseSectionProperties();
            }
        }

        public bool IsTaowareSection
        {
            get { return SelectedSection == MultiplayerSection.Taoware; }
        }

        public bool IsLanSection
        {
            get { return SelectedSection == MultiplayerSection.Lan; }
        }

        public bool IsServerSection
        {
            get { return SelectedSection == MultiplayerSection.Server; }
        }

        public bool IsLanImplemented
        {
            get { return true; }
        }

        public bool IsServerImplemented
        {
            get { return false; }
        }

        public string SectionTitle
        {
            get
            {
                if (IsLanSection)
                {
                    return L.MultiplayerUi.LanTitle;
                }

                return IsServerSection ? L.MultiplayerUi.ServerTitle : L.MultiplayerUi.TaowareTitle;
            }
        }

        public string SectionDescription
        {
            get
            {
                if (IsLanSection)
                {
                    return L.MultiplayerUi.LanDescription;
                }

                return IsServerSection ? L.MultiplayerUi.ServerDescription : L.MultiplayerUi.TaowareDescription;
            }
        }

        public string SectionAvailabilityText
        {
            get
            {
                if (IsLanSection)
                {
                    return L.MultiplayerUi.LanUnavailable;
                }

                return IsServerSection ? L.MultiplayerUi.ServerUnavailable : BackendStatusText;
            }
        }

        public string ConnectionLogText
        {
            get { return _connectionLogText; }
            private set
            {
                _connectionLogText = value ?? string.Empty;
                RaisePropertyChanged("ConnectionLogText");
                RaisePropertyChanged("HasConnectionLog");
            }
        }

        public bool HasConnectionLog
        {
            get { return ConnectionLogText.Length > 0; }
        }

        public bool IsConnectionLogExpanded
        {
            get { return _isConnectionLogExpanded; }
            set
            {
                if (_isConnectionLogExpanded == value)
                {
                    return;
                }

                _isConnectionLogExpanded = value;
                RaisePropertyChanged("IsConnectionLogExpanded");
            }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (_isBusy == value)
                {
                    return;
                }

                _isBusy = value;
                RaisePropertyChanged("IsBusy");
                RaiseCommandStates();
            }
        }

        public bool CanCreateRoom
        {
            get { return !IsBusy && IsCoreInstalled && HasSelectedInstance && !IsP2pSessionActive; }
        }

        public bool CanInviteFriends
        {
            get { return !IsBusy && IsXboxAccount && HasP2pRoomCode && IsXboxInviteConfigValid; }
        }

        public bool CanAcceptInvite
        {
            get { return !IsBusy && HasBackend; }
        }

        public bool CanActivateInvite
        {
            get { return !IsBusy && IsCoreInstalled && HasSelectedInstance && !IsP2pSessionActive && ActivationUri.Trim().Length > 0; }
        }

        public bool CanCloseRoom
        {
            get { return !IsBusy && (IsP2pSessionActive || (HasBackend && HasRoom)); }
        }

        public bool CanCopyInvite
        {
            get { return HasP2pRoomCode || HasInviteUri; }
        }

        public string StatusText
        {
            get
            {
                switch (_statusKind)
                {
                    case StatusKind.NoAccount:
                        return L.MultiplayerUi.NoAccount;
                    case StatusKind.LoadingFriends:
                        return L.MultiplayerUi.LoadingFriends;
                    case StatusKind.CreatingRoom:
                        return L.MultiplayerUi.CreatingRoom;
                    case StatusKind.Inviting:
                        return L.MultiplayerUi.SendingInvite;
                    case StatusKind.Accepting:
                        return L.MultiplayerUi.AcceptingInvite;
                    case StatusKind.Closing:
                        return L.MultiplayerUi.ClosingRoom;
                    case StatusKind.RegisteringProtocol:
                        return L.MultiplayerUi.RegisteringProtocol;
                    case StatusKind.RoomCreated:
                        return L.MultiplayerUi.RoomCreated;
                    case StatusKind.InviteSent:
                        return L.MultiplayerUi.InviteSent;
                    case StatusKind.InviteAccepted:
                        return L.MultiplayerUi.InviteAccepted;
                    case StatusKind.InviteCodeLoaded:
                        return L.MultiplayerUi.InviteCodeLoaded;
                    case StatusKind.FriendAdded:
                        return L.MultiplayerUi.FriendAdded;
                    case StatusKind.FriendRequestSent:
                        return L.MultiplayerUi.FriendRequestSent;
                    case StatusKind.FriendRemoved:
                        return L.MultiplayerUi.FriendRemoved;
                    case StatusKind.RoomClosed:
                        return L.MultiplayerUi.RoomClosed;
                    case StatusKind.ProtocolRegistered:
                        return L.MultiplayerUi.ProtocolRegistered;
                    case StatusKind.ProtocolUnavailable:
                        return L.MultiplayerUi.ProtocolUnavailable;
                    case StatusKind.ServerJoined:
                        return L.MultiplayerUi.ServerJoined;
                    case StatusKind.Error:
                        return _errorMessage;
                    default:
                        return L.MultiplayerUi.StatusReady;
                }
            }
        }

        public bool HasError
        {
            get { return _statusKind == StatusKind.Error; }
        }

        public bool HasStatusMessage
        {
            get { return _statusKind != StatusKind.Ready && !string.IsNullOrEmpty(StatusText); }
        }

        public void RefreshAccount()
        {
            CurrentAccount = _accounts.SelectedAccount;
            Backend = CurrentAccount == null ? null : _backendSelector.Select(CurrentAccount);
            Friends = new List<Friend>();
            FriendRequests = new List<FriendRequest>();
            SelectedFriend = null;
            CurrentRoom = null;
            LastInvite = null;
            InviteHandleId = string.Empty;
            PendingInvite = null;
            InviteUri = string.Empty;
            RaisePropertyChanged("IsXboxInviteConfigValid");
            RaisePropertyChanged("IsXboxInviteConfigMissing");
            SetStatus(HasAccount ? StatusKind.Ready : StatusKind.NoAccount);
            if (IsXboxAccount)
            {
                _ = LoadFriendsAsync();
            }
            else
            {
                _ = _presence.UpdateAsync(CurrentAccount as MicrosoftAccount, null, false, CancellationToken.None);
            }
        }

        public void SelectSection(string section)
        {
            if (string.Equals(section, MultiplayerSection.Lan, StringComparison.OrdinalIgnoreCase))
            {
                SelectedSection = MultiplayerSection.Lan;
                EnsureServerListAutoRefresh();
            }
            else if (string.Equals(section, MultiplayerSection.Server, StringComparison.OrdinalIgnoreCase))
            {
                SelectedSection = MultiplayerSection.Server;
                StopServerListTimer();
            }
            else
            {
                SelectedSection = MultiplayerSection.Taoware;
                StopServerListTimer();
            }
        }

        private void OnAccountsChanged()
        {
            _dispatcher.Post(() =>
            {
                IAccount selected = _accounts.SelectedAccount;
                string currentId = CurrentAccount == null ? null : CurrentAccount.Id;
                string selectedId = selected == null ? null : selected.Id;
                if (!string.Equals(currentId, selectedId, StringComparison.Ordinal) || ReferenceEquals(CurrentAccount, null) != ReferenceEquals(selected, null))
                {
                    RefreshAccount();
                }
            });
        }

        private void SetInput(ref string field, string value, string propertyName)
        {
            string next = value ?? string.Empty;
            if (field == next)
            {
                return;
            }

            field = next;
            RaisePropertyChanged(propertyName);
        }

        private void RefreshFilteredFriends()
        {
            string filter = _friendSearchText == null ? string.Empty : _friendSearchText.Trim();
            var filtered = new List<Friend>();
            foreach (Friend friend in _friends)
            {
                if (filter.Length == 0 ||
                    (friend.Gamertag != null && friend.Gamertag.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (friend.Xuid != null && friend.Xuid.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    filtered.Add(friend);
                }
            }

            filtered.Sort((left, right) =>
            {
                int onlineOrder = right.IsOnline.CompareTo(left.IsOnline);
                return onlineOrder != 0 ? onlineOrder : string.Compare(left.Gamertag, right.Gamertag, StringComparison.CurrentCultureIgnoreCase);
            });
            _filteredFriends = filtered;
            RaisePropertyChanged("FilteredFriends");
            RaisePropertyChanged("HasFilteredFriends");
            RaisePropertyChanged("ShowsFriendSearchEmpty");
        }

        private void SetStatus(StatusKind status)
        {
            _statusKind = status;
            if (status != StatusKind.Error)
            {
                _errorMessage = string.Empty;
            }

            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("HasError");
            RaisePropertyChanged("HasStatusMessage");
            RaisePropertyChanged("ShowEmptyFriendsText");
        }

        private void SetError(string message)
        {
            _errorMessage = message ?? L.MultiplayerUi.OperationFailed;
            SetStatus(StatusKind.Error);
        }

        private void RaiseSectionProperties()
        {
            RaisePropertyChanged("IsTaowareSection");
            RaisePropertyChanged("IsLanSection");
            RaisePropertyChanged("IsServerSection");
            RaisePropertyChanged("SectionTitle");
            RaisePropertyChanged("SectionDescription");
            RaisePropertyChanged("SectionAvailabilityText");
        }

        private void RaiseCommandStates()
        {
            if (InitializeCommand == null)
            {
                return;
            }

            InitializeCommand.RaiseCanExecuteChanged();
            LoadFriendsCommand.RaiseCanExecuteChanged();
            AddFriendCommand.RaiseCanExecuteChanged();
            RemoveFriendCommand.RaiseCanExecuteChanged();
            CreateRoomCommand.RaiseCanExecuteChanged();
            InviteFriendCommand.RaiseCanExecuteChanged();
            AcceptInviteCommand.RaiseCanExecuteChanged();
            ActivateInviteCommand.RaiseCanExecuteChanged();
            CloseRoomCommand.RaiseCanExecuteChanged();
            RegisterProtocolCommand.RaiseCanExecuteChanged();
            InstallCoreCommand.RaiseCanExecuteChanged();
            ConfigureCoreCommand.RaiseCanExecuteChanged();
            LaunchGameCommand.RaiseCanExecuteChanged();
            CopyInviteCommand.RaiseCanExecuteChanged();
            CopyOwnFriendCodeCommand.RaiseCanExecuteChanged();
            CopyInviteHandleCommand.RaiseCanExecuteChanged();
            PullInviteCommand.RaiseCanExecuteChanged();
            RaisePropertyChanged("CanInviteFriends");
            RefreshServersCommand.RaiseCanExecuteChanged();
            AddCustomServerCommand.RaiseCanExecuteChanged();
            RemoveCustomServerCommand.RaiseCanExecuteChanged();
        }

        private enum StatusKind
        {
            None,
            Ready,
            NoAccount,
            LoadingFriends,
            CreatingRoom,
            Inviting,
            Accepting,
            Closing,
            RegisteringProtocol,
            RoomCreated,
            InviteSent,
            InviteAccepted,
            InviteCodeLoaded,
            RoomClosed,
            FriendAdded,
            FriendRequestSent,
            FriendRemoved,
            ProtocolRegistered,
            ProtocolUnavailable,
            ServerJoined,
            Error,
        }
    }
}
