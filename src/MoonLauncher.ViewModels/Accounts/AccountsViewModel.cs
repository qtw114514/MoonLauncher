using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;
using MoonLauncher.ViewModels.Settings;

namespace MoonLauncher.ViewModels.Accounts
{
    public sealed class AccountsViewModel : LocalizedViewModelBase
    {
        public const string AddKindOffline = "offline";
        public const string AddKindMicrosoft = "microsoft";
        public const string AddKindYggdrasil = "yggdrasil";

        private readonly AccountService _accounts;
        private readonly MicrosoftAuth _microsoftAuth;
        private readonly YggdrasilAuth _yggdrasilAuth;
        private readonly IAvatarService _avatarService;
        private readonly IImageDecoder _imageDecoder;
        private readonly IShellService _shell;
        private readonly IClipboardService _clipboard;
        private readonly IDialogService _dialogs;
        private readonly IFilePickerService _filePicker;
        private readonly SkinChangeService _skinChangeService;
        private readonly OfflineSkinStore _offlineSkinStore;
        private OfflineAccount _editingOfflineAccount;
        private AccountRow _editingSkinRow;
        private bool _isSkinBusy;
        private bool _isSkinDialogOpen;
        private byte[] _skinPreview;
        private double _previewYaw = 30;
        private double _previewPitch;
        private SettingOption _selectedOfflineSkinModel;
        private IList<SettingOption> _offlineSkinModelOptions;

        private List<AccountRow> _accountsList = new List<AccountRow>();
        private AccountRow _selectedAccount;
        private bool _syncingSelection;
        private string _offlineName = string.Empty;
        private string _yggdrasilBaseUrl = "https://littleskin.cn/api/yggdrasil";
        private string _yggdrasilUserName = string.Empty;
        private string _yggdrasilPassword = string.Empty;
        private bool _isWaitingDeviceCode;
        private DeviceCode _activeDeviceCode;
        private string _microsoftStatusText = string.Empty;
        private string _statusText;
        private CancellationTokenSource _loginCts;
        private CancellationTokenSource _yggdrasilCts;
        private bool _isManagerDialogOpen;
        private bool _isAddDialogOpen;
        private string _addKind = AddKindOffline;
        private bool _hasAddError;
        private string _addErrorText = string.Empty;
        private bool _returnToManager;

        public AccountsViewModel(
            IUiDispatcher dispatcher,
            AccountService accounts,
            MicrosoftAuth microsoftAuth,
            YggdrasilAuth yggdrasilAuth,
            IAvatarService avatarService,
            IImageDecoder imageDecoder,
            IShellService shell,
            IClipboardService clipboard,
            IDialogService dialogs,
            IFilePickerService filePicker = null,
            IHttpClient http = null)
            : base(dispatcher)
        {
            if (accounts == null)
            {
                throw new ArgumentNullException("accounts");
            }

            if (microsoftAuth == null)
            {
                throw new ArgumentNullException("microsoftAuth");
            }

            if (yggdrasilAuth == null)
            {
                throw new ArgumentNullException("yggdrasilAuth");
            }

            if (avatarService == null)
            {
                throw new ArgumentNullException("avatarService");
            }

            if (imageDecoder == null)
            {
                throw new ArgumentNullException("imageDecoder");
            }

            if (shell == null)
            {
                throw new ArgumentNullException("shell");
            }

            if (clipboard == null)
            {
                throw new ArgumentNullException("clipboard");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            _accounts = accounts;
            _microsoftAuth = microsoftAuth;
            _yggdrasilAuth = yggdrasilAuth;
            _avatarService = avatarService;
            _imageDecoder = imageDecoder;
            _shell = shell;
            _clipboard = clipboard;
            _dialogs = dialogs;
            _filePicker = filePicker;
            _skinChangeService = new SkinChangeService(http ?? new NetHttpClient());
            _offlineSkinStore = new OfflineSkinStore(AppPaths.ConfigDir);
            _offlineSkinModelOptions = new List<SettingOption>
            {
                new SettingOption("classic", () => L.AccountsUi.SkinModelClassic),
                new SettingOption("slim", () => L.AccountsUi.SkinModelSlim),
            };
            _selectedOfflineSkinModel = _offlineSkinModelOptions[0];

            DeleteAccountCommand = new AsyncRelayCommand(parameter => DeleteAccountAsync((AccountRow)parameter), null);
            ReloginAccountCommand = new AsyncRelayCommand(parameter => ReloginAccountAsync((AccountRow)parameter), null);
            AddOfflineCommand = new AsyncRelayCommand(AddOfflineAsync, null);
            AddMicrosoftCommand = new AsyncRelayCommand(AddMicrosoftAsync, () => !_isWaitingDeviceCode);
            CancelMicrosoftCommand = new RelayCommand(CancelMicrosoftLogin, () => _isWaitingDeviceCode);
            OpenVerificationCommand = new RelayCommand(OpenVerificationPage, () => _activeDeviceCode != null);
            CopyUserCodeCommand = new RelayCommand(CopyUserCode, () => _activeDeviceCode != null);
            AddYggdrasilCommand = new AsyncRelayCommand(AddYggdrasilAsync, null);
            OpenManagerCommand = new RelayCommand(OpenManager, null);
            CloseManagerCommand = new RelayCommand(CloseManagerDialog, null);
            OpenAddDialogCommand = new RelayCommand(OpenAddDialog, null);
            CloseAddDialogCommand = new RelayCommand(CloseAddDialog, null);
            SelectAddKindCommand = new RelayCommand(parameter => SelectAddKind(parameter as string), parameter => !_isWaitingDeviceCode);
            ConfirmAddCommand = new AsyncRelayCommand(ConfirmAddAsync, () => !_isWaitingDeviceCode);
            SelectAccountCommand = new RelayCommand(parameter => SelectedAccount = parameter as AccountRow, null);
            UploadGameSkinCommand = new AsyncRelayCommand(parameter => UploadGameSkinAsync((AccountRow)parameter), parameter => CanEditSkin);
            ApplyCapeCommand = new AsyncRelayCommand(parameter => ApplyCapeAsync((AccountRow)parameter, parameter as SettingOption), parameter => CanEditSkin);
            OpenSkinCommand = new RelayCommand(parameter => { var ignored = OpenSkinAsync((AccountRow)parameter); }, null);
            CloseSkinCommand = new RelayCommand(CloseSkinDialog, null);
            RefreshSkinCommand = new AsyncRelayCommand(parameter => RefreshSkinAsync((AccountRow)parameter), parameter => CanRefreshSkin);
            OpenSkinSiteCommand = new RelayCommand(parameter => OpenSkinSite((AccountRow)parameter), null);
            PickOfflineSkinCommand = new AsyncRelayCommand(PickOfflineSkinAsync, () => CanEditOfflineSkin);
            ClearOfflineSkinCommand = new RelayCommand(ClearOfflineSkin, () => CanEditOfflineSkin);

            _statusText = L.App.StatusReady;
            _accounts.Store.Changed += OnStoreChanged;
            _accounts.ReloginStateChanged += OnReloginStateChanged;
            _avatarService.Changed += OnAvatarChanged;
            RefreshAccounts();
        }

        public AsyncRelayCommand DeleteAccountCommand { get; private set; }

        public AsyncRelayCommand ReloginAccountCommand { get; private set; }

        public AsyncRelayCommand AddOfflineCommand { get; private set; }

        public AsyncRelayCommand AddMicrosoftCommand { get; private set; }

        public RelayCommand CancelMicrosoftCommand { get; private set; }

        public RelayCommand OpenVerificationCommand { get; private set; }

        public RelayCommand CopyUserCodeCommand { get; private set; }

        public AsyncRelayCommand AddYggdrasilCommand { get; private set; }

        public RelayCommand OpenManagerCommand { get; private set; }

        public RelayCommand CloseManagerCommand { get; private set; }

        public RelayCommand OpenAddDialogCommand { get; private set; }

        public RelayCommand CloseAddDialogCommand { get; private set; }

        public RelayCommand SelectAddKindCommand { get; private set; }

        public AsyncRelayCommand ConfirmAddCommand { get; private set; }

        public RelayCommand SelectAccountCommand { get; private set; }
        public AsyncRelayCommand UploadGameSkinCommand { get; private set; }
        public AsyncRelayCommand ApplyCapeCommand { get; private set; }
        public RelayCommand OpenSkinCommand { get; private set; }
        public RelayCommand CloseSkinCommand { get; private set; }
        public AsyncRelayCommand RefreshSkinCommand { get; private set; }
        public RelayCommand OpenSkinSiteCommand { get; private set; }
        public AsyncRelayCommand PickOfflineSkinCommand { get; private set; }
        public RelayCommand ClearOfflineSkinCommand { get; private set; }

        public string ManageSkinLabel { get { return L.AccountsUi.ManageSkin; } }
        public string ChangeGameSkinLabel { get { return L.AccountsUi.ChangeGameSkin; } }
        public string CapesLabel { get { return L.AccountsUi.CapesLabel; } }
        public string OpenSkinSiteLabel { get { return L.AccountsUi.OpenSkinSite; } }
        public string RefreshSkinLabel { get { return L.AccountsUi.RefreshSkin; } }
        public bool CanEditSkin { get { return !_isSkinBusy && _filePicker != null && _imageDecoder is ISkinImageDecoder; } }
        public bool CanRefreshSkin { get { return !_isSkinBusy; } }

        private void SetSkinBusy(bool value)
        {
            RunOnUi(() =>
            {
                if (_isSkinBusy == value)
                {
                    return;
                }

                _isSkinBusy = value;
                RaisePropertyChanged("CanEditSkin");
                RaisePropertyChanged("CanRefreshSkin");
                UploadGameSkinCommand.RaiseCanExecuteChanged();
                ApplyCapeCommand.RaiseCanExecuteChanged();
                RefreshSkinCommand.RaiseCanExecuteChanged();
                RaisePropertyChanged("CanEditOfflineSkin");
                PickOfflineSkinCommand.RaiseCanExecuteChanged();
                ClearOfflineSkinCommand.RaiseCanExecuteChanged();
            });
        }

        public IList<SettingOption> OfflineSkinModelOptions { get { return _offlineSkinModelOptions; } }
        public string OfflineSkinTitleLabel { get { return L.AccountsUi.ManageSkin; } }
        public string PickSkinPngLabel { get { return L.AccountsUi.PickSkinPng; } }
        public string ClearCustomSkinLabel { get { return L.AccountsUi.ClearCustomSkin; } }
        public bool CanEditOfflineSkin { get { return _editingOfflineAccount != null && _filePicker != null && _imageDecoder is ISkinImageDecoder && !_isSkinBusy; } }

        public AccountRow EditingSkinRow { get { return _editingSkinRow; } }
        public bool IsSkinDialogOffline { get { return _editingSkinRow != null && _editingSkinRow.IsOffline; } }
        public bool IsSkinDialogMicrosoft { get { return _editingSkinRow != null && _editingSkinRow.IsMicrosoft; } }
        public bool IsSkinDialogYggdrasil { get { return _editingSkinRow != null && _editingSkinRow.IsYggdrasil; } }
        public bool IsSkinDialogOnline { get { return _editingSkinRow != null && !_editingSkinRow.IsOffline; } }

        public bool IsSkinDialogOpen
        {
            get { return _isSkinDialogOpen; }
            private set
            {
                if (_isSkinDialogOpen == value)
                {
                    return;
                }

                _isSkinDialogOpen = value;
                RaisePropertyChanged("IsSkinDialogOpen");
            }
        }

        public byte[] SkinPreview
        {
            get { return _skinPreview; }
            private set
            {
                _skinPreview = value;
                RaisePropertyChanged("SkinPreview");
                RaisePropertyChanged("HasSkinPreview");
            }
        }

        public bool HasSkinPreview { get { return _skinPreview != null && _skinPreview.Length > 0; } }

        public SettingOption SelectedOfflineSkinModel
        {
            get { return _selectedOfflineSkinModel; }
            set
            {
                if (value == null || ReferenceEquals(_selectedOfflineSkinModel, value))
                {
                    return;
                }

                _selectedOfflineSkinModel = value;
                RaisePropertyChanged("SelectedOfflineSkinModel");
                var ignored = RefreshSkinPreviewAsync();
            }
        }

        public Action<string> ToastRequested { get; set; }

        public string Title
        {
            get { return L.AccountsUi.Title; }
        }

        public string ListSectionLabel
        {
            get { return L.AccountsUi.ListSection; }
        }

        public string EmptyHintLabel
        {
            get { return L.AccountsUi.EmptyHint; }
        }

        public string DeleteLabel
        {
            get { return L.AccountsUi.Delete; }
        }

        public string ReloginLabel
        {
            get { return L.AccountsUi.Relogin; }
        }

        public string ReloginButtonLabel { get { return L.AccountsUi.Relogin; } }

        public string SkinModelLabel { get { return L.AccountsUi.SkinModelLabel; } }

        public string ExpiredBadgeLabel
        {
            get { return L.AccountsUi.ExpiredBadge; }
        }

        public string OfflineSectionLabel
        {
            get { return L.AccountsUi.OfflineSection; }
        }

        public string OfflineNameLabel
        {
            get { return L.AccountsUi.OfflineName; }
        }

        public string OfflineAddLabel
        {
            get { return L.AccountsUi.OfflineAdd; }
        }

        public string MicrosoftSectionLabel
        {
            get { return L.AccountsUi.MicrosoftSection; }
        }

        public string MicrosoftStartLabel
        {
            get { return L.AccountsUi.MicrosoftStart; }
        }

        public string DeviceCodeTitleLabel
        {
            get { return L.AccountsUi.DeviceCodeTitle; }
        }

        public string DeviceCodeHintLabel
        {
            get { return L.AccountsUi.DeviceCodeHint; }
        }

        public string UserCodeLabel
        {
            get { return L.AccountsUi.UserCode; }
        }

        public string OpenVerificationLabel
        {
            get { return L.AccountsUi.OpenVerification; }
        }

        public string CopyCodeLabel
        {
            get { return L.AccountsUi.CopyCode; }
        }

        public string MicrosoftCancelLabel
        {
            get { return L.AccountsUi.MicrosoftCancel; }
        }

        public string YggdrasilSectionLabel
        {
            get { return L.AccountsUi.YggdrasilSection; }
        }

        public string BaseUrlLabel
        {
            get { return L.AccountsUi.BaseUrl; }
        }

        public string UserNameLabel
        {
            get { return L.AccountsUi.UserName; }
        }

        public string PasswordLabel
        {
            get { return L.AccountsUi.Password; }
        }

        public string YggdrasilAddLabel
        {
            get { return L.AccountsUi.YggdrasilAdd; }
        }

        public string ManagerTitleLabel { get { return L.AccountsUi.ManagerTitle; } }
        public string ManagerNoteLabel { get { return L.AccountsUi.ManagerNote; } }
        public string AddAccountLabel { get { return L.AccountsUi.AddAccount; } }
        public string AddDialogTitle { get { return L.AccountsUi.AddTitle; } }
        public string AddTypeLabel { get { return L.AccountsUi.AddType; } }
        public string TypeOfflineLabel { get { return L.AccountsUi.TypeOffline; } }
        public string TypeMicrosoftLabel { get { return L.AccountsUi.TypeMicrosoft; } }
        public string TypeYggdrasilLabel { get { return L.AccountsUi.TypeYggdrasil; } }
        public string DoneLabel { get { return L.Ui.CommonDone; } }
        public string CurrentLabel { get { return L.AccountsUi.Current; } }

        public string AddConfirmLabel
        {
            get
            {
                if (AddKind == AddKindMicrosoft)
                {
                    return L.AccountsUi.AddConfirmMicrosoft;
                }

                if (AddKind == AddKindYggdrasil)
                {
                    return L.AccountsUi.AddConfirmYggdrasil;
                }

                return L.AccountsUi.AddConfirm;
            }
        }

        public bool IsManagerDialogOpen
        {
            get { return _isManagerDialogOpen; }
            private set
            {
                if (_isManagerDialogOpen == value)
                {
                    return;
                }

                _isManagerDialogOpen = value;
                RaisePropertyChanged("IsManagerDialogOpen");
            }
        }

        public bool IsAddDialogOpen
        {
            get { return _isAddDialogOpen; }
            private set
            {
                if (_isAddDialogOpen == value)
                {
                    return;
                }

                _isAddDialogOpen = value;
                RaisePropertyChanged("IsAddDialogOpen");
            }
        }

        public string AddKind
        {
            get { return _addKind; }
            private set
            {
                if (_addKind == value)
                {
                    return;
                }

                _addKind = value;
                RaisePropertyChanged("AddKind");
                RaisePropertyChanged("IsOfflineKind");
                RaisePropertyChanged("IsMicrosoftKind");
                RaisePropertyChanged("IsYggdrasilKind");
                RaisePropertyChanged("AddConfirmLabel");
            }
        }

        public bool IsOfflineKind { get { return _addKind == AddKindOffline; } }

        public bool IsMicrosoftKind { get { return _addKind == AddKindMicrosoft; } }

        public bool IsYggdrasilKind { get { return _addKind == AddKindYggdrasil; } }

        public bool HasAddError
        {
            get { return _hasAddError; }
            private set
            {
                if (_hasAddError == value)
                {
                    return;
                }

                _hasAddError = value;
                RaisePropertyChanged("HasAddError");
            }
        }

        public string AddErrorText
        {
            get { return _addErrorText; }
            private set
            {
                if (_addErrorText == value)
                {
                    return;
                }

                _addErrorText = value;
                RaisePropertyChanged("AddErrorText");
            }
        }

        public IList<AccountRow> Accounts
        {
            get { return _accountsList; }
        }

        public AccountRow SelectedAccount
        {
            get { return _selectedAccount; }
            set
            {
                if (ReferenceEquals(_selectedAccount, value))
                {
                    return;
                }

                _selectedAccount = value;
                RaisePropertyChanged("SelectedAccount");
                if (!_syncingSelection)
                {
                    _accounts.SelectedAccount = value == null ? null : value.Account;
                    UpdateCurrentFlags();
                    if (value != null)
                    {
                        Notify(string.Format(L.AccountsUi.Switched, value.UserName));
                    }
                }
            }
        }

        public string OfflineName
        {
            get { return _offlineName; }
            set
            {
                if (_offlineName == value)
                {
                    return;
                }

                _offlineName = value;
                RaisePropertyChanged("OfflineName");
            }
        }

        public string YggdrasilBaseUrl
        {
            get { return _yggdrasilBaseUrl; }
            set
            {
                if (_yggdrasilBaseUrl == value)
                {
                    return;
                }

                _yggdrasilBaseUrl = value;
                RaisePropertyChanged("YggdrasilBaseUrl");
            }
        }

        public string YggdrasilUserName
        {
            get { return _yggdrasilUserName; }
            set
            {
                if (_yggdrasilUserName == value)
                {
                    return;
                }

                _yggdrasilUserName = value;
                RaisePropertyChanged("YggdrasilUserName");
            }
        }

        public string YggdrasilPassword
        {
            get { return _yggdrasilPassword; }
            set
            {
                if (_yggdrasilPassword == value)
                {
                    return;
                }

                _yggdrasilPassword = value;
                RaisePropertyChanged("YggdrasilPassword");
            }
        }

        public bool IsWaitingDeviceCode
        {
            get { return _isWaitingDeviceCode; }
            private set
            {
                if (_isWaitingDeviceCode == value)
                {
                    return;
                }

                _isWaitingDeviceCode = value;
                RaisePropertyChanged("IsWaitingDeviceCode");
                AddMicrosoftCommand.RaiseCanExecuteChanged();
                CancelMicrosoftCommand.RaiseCanExecuteChanged();
                SelectAddKindCommand.RaiseCanExecuteChanged();
                ConfirmAddCommand.RaiseCanExecuteChanged();
            }
        }

        public DeviceCode ActiveDeviceCode
        {
            get { return _activeDeviceCode; }
            private set
            {
                if (ReferenceEquals(_activeDeviceCode, value))
                {
                    return;
                }

                _activeDeviceCode = value;
                RaisePropertyChanged("ActiveDeviceCode");
                OpenVerificationCommand.RaiseCanExecuteChanged();
                CopyUserCodeCommand.RaiseCanExecuteChanged();
            }
        }

        public string MicrosoftStatusText
        {
            get { return _microsoftStatusText; }
            private set
            {
                if (_microsoftStatusText == value)
                {
                    return;
                }

                _microsoftStatusText = value;
                RaisePropertyChanged("MicrosoftStatusText");
            }
        }

        public string StatusText
        {
            get { return _statusText; }
            private set
            {
                if (_statusText == value)
                {
                    return;
                }

                _statusText = value;
                RaisePropertyChanged("StatusText");
            }
        }

        public void OpenManager()
        {
            RefreshAccounts();
            IsManagerDialogOpen = true;
            NotifyRecoveryIfNeeded();
        }

        public void NotifyRecoveryIfNeeded()
        {
            string backupPath = _accounts.Store.ConsumeRecoveryBackupPath();
            if (string.IsNullOrEmpty(backupPath))
            {
                return;
            }

            string message = string.Format(L.Accounts.Store.BackupNotice, backupPath);
            StatusText = message;
            Notify(message);
        }

        public void CloseManagerDialog()
        {
            IsManagerDialogOpen = false;
        }

        public void OpenAddDialog()
        {
            OfflineName = string.Empty;
            YggdrasilPassword = string.Empty;
            HasAddError = false;
            AddErrorText = string.Empty;
            AddKind = AddKindOffline;
            _returnToManager = IsManagerDialogOpen;
            IsManagerDialogOpen = false;
            IsAddDialogOpen = true;
        }

        public void CloseAddDialog()
        {
            CloseAddDialogCore(true);
        }

        internal void CloseAddDialogFromOverlay()
        {
            CloseAddDialogCore(false);
        }

        private void CloseAddDialogCore(bool returnToManager)
        {
            if (_isWaitingDeviceCode)
            {
                CancelMicrosoftLogin();
            }

            CancelYggdrasilLogin();
            IsAddDialogOpen = false;
            if (returnToManager && _returnToManager)
            {
                IsManagerDialogOpen = true;
            }
        }

        public async Task AddOfflineAsync()
        {
            string name = (_offlineName ?? string.Empty).Trim();
            if (!OfflineAccount.IsValidName(name))
            {
                if (IsAddDialogOpen)
                {
                    ShowAddError(L.Accounts.Offline.InvalidName);
                }
                else
                {
                    await ShowError(L.Accounts.Offline.InvalidName).ConfigureAwait(false);
                }

                return;
            }

            try
            {
                _accounts.Store.Add(new OfflineAccount(name));
            }
            catch (Exception ex)
            {
                if (IsAddDialogOpen)
                {
                    ShowAddError(ex.Message);
                }
                else
                {
                    await ShowError(ex.Message).ConfigureAwait(false);
                }

                return;
            }

            OfflineName = string.Empty;
            StatusText = string.Format(L.AccountsUi.Added, name);
            Notify(StatusText);
            if (IsAddDialogOpen)
            {
                CloseAddDialog();
            }
        }

        public async Task AddMicrosoftAsync()
        {
            if (_isWaitingDeviceCode)
            {
                return;
            }

            HasAddError = false;
            AddErrorText = string.Empty;
            IsWaitingDeviceCode = true;
            MicrosoftStatusText = string.Empty;
            _loginCts = new CancellationTokenSource();
            CancellationToken cancellationToken = _loginCts.Token;
            bool added = false;
            try
            {
                DeviceCode code = await _microsoftAuth.BeginAsync(AccountService.MicrosoftClientId, cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                RunOnUi(() =>
                {
                    ActiveDeviceCode = code;
                    CopyUserCode();
                });
                var status = new Progress<string>(text => RunOnUi(() => MicrosoftStatusText = text));
                MicrosoftAccount account = await _microsoftAuth.CompleteAsync(code, status, cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                added = TryStoreAccount(account);
                if (added)
                {
                    RunOnUi(() => StatusText = string.Format(L.AccountsUi.Added, account.UserName));
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("microsoft login failed: " + ex);
                RunOnUi(() =>
                {
                    StatusText = ex.Message;
                    if (IsAddDialogOpen)
                    {
                        ShowAddError(ex.Message);
                    }
                });
            }
            finally
            {
                RunOnUi(() =>
                {
                    _loginCts = null;
                    ActiveDeviceCode = null;
                    MicrosoftStatusText = string.Empty;
                    IsWaitingDeviceCode = false;
                });
            }

            if (added)
            {
                string message = StatusText;
                RunOnUi(() =>
                {
                    Notify(message);
                    if (IsAddDialogOpen)
                    {
                        CloseAddDialog();
                    }
                });
            }
        }

        public async Task AddYggdrasilAsync()
        {
            string baseUrl = (_yggdrasilBaseUrl ?? string.Empty).Trim();
            string userName = (_yggdrasilUserName ?? string.Empty).Trim();
            if (baseUrl.Length == 0 || userName.Length == 0 || string.IsNullOrEmpty(_yggdrasilPassword))
            {
                if (IsAddDialogOpen)
                {
                    ShowAddError(L.Accounts.Yggdrasil.EmptyInput);
                }
                else
                {
                    await ShowError(L.Accounts.Yggdrasil.EmptyInput).ConfigureAwait(false);
                }

                return;
            }

            HasAddError = false;
            AddErrorText = string.Empty;
            _yggdrasilCts = new CancellationTokenSource();
            CancellationToken cancellationToken = _yggdrasilCts.Token;
            try
            {
                YggdrasilAccount account = await _yggdrasilAuth.LoginAsync(baseUrl, userName, _yggdrasilPassword, cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                if (!TryStoreAccount(account))
                {
                    return;
                }

                RunOnUi(() =>
                {
                    YggdrasilPassword = string.Empty;
                    StatusText = string.Format(L.AccountsUi.Added, account.UserName);
                    Notify(StatusText);
                    if (IsAddDialogOpen)
                    {
                        CloseAddDialog();
                    }
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (IsAddDialogOpen)
                {
                    RunOnUi(() => ShowAddError(ex.Message));
                }
                else
                {
                    await ShowError(ex.Message).ConfigureAwait(false);
                }
            }
            finally
            {
                _yggdrasilCts = null;
            }
        }

        private bool TryStoreAccount(IAccount account)
        {
            try
            {
                _accounts.SaveInteractiveLogin(account);
                _avatarService.ClearCache(account);
                return true;
            }
            catch (Exception ex)
            {
                RunOnUi(() =>
                {
                    StatusText = ex.Message;
                    if (IsAddDialogOpen)
                    {
                        ShowAddError(ex.Message);
                    }
                });
                return false;
            }
        }

        public Task ReloginAccountAsync(AccountRow row)
        {
            if (row == null)
            {
                return Task.CompletedTask;
            }

            if (row.Account.Kind == AccountKind.Microsoft)
            {
                if (!IsAddDialogOpen)
                {
                    OpenAddDialog();
                }

                AddKind = AddKindMicrosoft;
                return AddMicrosoftAsync();
            }

            var yggdrasil = row.Account as YggdrasilAccount;
            if (yggdrasil == null)
            {
                return Task.CompletedTask;
            }

            OpenAddDialog();
            AddKind = AddKindYggdrasil;
            YggdrasilBaseUrl = yggdrasil.BaseUrl;
            return Task.CompletedTask;
        }

        public Task ConfirmAddAsync()
        {
            if (AddKind == AddKindMicrosoft)
            {
                return AddMicrosoftAsync();
            }

            if (AddKind == AddKindYggdrasil)
            {
                return AddYggdrasilAsync();
            }

            return AddOfflineAsync();
        }

        private void SelectAddKind(string kind)
        {
            if (string.IsNullOrEmpty(kind) || _isWaitingDeviceCode)
            {
                return;
            }

            HasAddError = false;
            AddErrorText = string.Empty;
            AddKind = kind;
        }

        private void ShowAddError(string message)
        {
            AddErrorText = message;
            HasAddError = true;
        }

        private void Notify(string message)
        {
            try
            {
                RunOnUi(() =>
                {
                    var handler = ToastRequested;
                    if (handler != null && !string.IsNullOrEmpty(message))
                    {
                        handler(message);
                    }
                });
            }
            catch (Exception ex)
            {
                Log.Warn("toast notification failed: " + ex);
            }
        }

        public async Task DeleteAccountAsync(AccountRow row)
        {
            if (row == null)
            {
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(L.AccountsUi.DeleteTitle, string.Format(L.AccountsUi.DeleteConfirm, row.UserName)).ConfigureAwait(false);
            if (!confirmed)
            {
                return;
            }

            bool removed;
            try
            {
                removed = _accounts.Store.Remove(row.Account.Id);
            }
            catch (Exception ex)
            {
                RunOnUi(() => { var ignored = ShowError(ex.Message); });
                return;
            }

            if (removed)
            {
                string message = string.Format(L.AccountsUi.Removed, row.UserName);
                RunOnUi(() =>
                {
                    StatusText = message;
                    Notify(message);
                });
            }
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("ListSectionLabel");
            RaisePropertyChanged("EmptyHintLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("ReloginLabel");
            RaisePropertyChanged("ReloginButtonLabel");
            RaisePropertyChanged("SkinModelLabel");
            RaisePropertyChanged("ExpiredBadgeLabel");
            RaisePropertyChanged("OfflineSectionLabel");
            RaisePropertyChanged("OfflineNameLabel");
            RaisePropertyChanged("OfflineAddLabel");
            RaisePropertyChanged("MicrosoftSectionLabel");
            RaisePropertyChanged("MicrosoftStartLabel");
            RaisePropertyChanged("DeviceCodeTitleLabel");
            RaisePropertyChanged("DeviceCodeHintLabel");
            RaisePropertyChanged("UserCodeLabel");
            RaisePropertyChanged("OpenVerificationLabel");
            RaisePropertyChanged("CopyCodeLabel");
            RaisePropertyChanged("MicrosoftCancelLabel");
            RaisePropertyChanged("YggdrasilSectionLabel");
            RaisePropertyChanged("BaseUrlLabel");
            RaisePropertyChanged("UserNameLabel");
            RaisePropertyChanged("PasswordLabel");
            RaisePropertyChanged("YggdrasilAddLabel");
            RaisePropertyChanged("ManagerTitleLabel");
            RaisePropertyChanged("ManagerNoteLabel");
            RaisePropertyChanged("AddAccountLabel");
            RaisePropertyChanged("AddDialogTitle");
            RaisePropertyChanged("AddTypeLabel");
            RaisePropertyChanged("TypeOfflineLabel");
            RaisePropertyChanged("TypeMicrosoftLabel");
            RaisePropertyChanged("TypeYggdrasilLabel");
            RaisePropertyChanged("DoneLabel");
            RaisePropertyChanged("CurrentLabel");
            RaisePropertyChanged("AddConfirmLabel");
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("ManageSkinLabel");
            RaisePropertyChanged("OpenSkinSiteLabel");
            RaisePropertyChanged("RefreshSkinLabel");
            RaisePropertyChanged("OfflineSkinTitleLabel");
            RefreshAccounts();
        }

        private void OnStoreChanged()
        {
            RunOnUi(RefreshAccounts);
        }

        private void OnReloginStateChanged()
        {
            RunOnUi(RefreshAccounts);
        }

        private void OnAvatarChanged(IAccount account)
        {
            RunOnUi(() =>
            {
                for (int i = 0; i < _accountsList.Count; i++)
                {
                    if (account != null && string.Equals(_accountsList[i].Account.Id, account.Id, StringComparison.Ordinal))
                    {
                        Task load = LoadAvatarAsync(_accountsList[i]);
                    }
                }
            });
        }

        private void RefreshAccounts()
        {
            IList<IAccount> accounts = _accounts.Store.List();
            var rows = new List<AccountRow>(accounts.Count);
            for (int i = 0; i < accounts.Count; i++)
            {
                rows.Add(new AccountRow(accounts[i], _accounts.NeedsRelogin(accounts[i])));
            }

            IAccount selected = _accounts.SelectedAccount;
            _syncingSelection = true;
            try
            {
                _accountsList = rows;
                RaisePropertyChanged("Accounts");
                _selectedAccount = null;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (selected != null && string.Equals(rows[i].Account.Id, selected.Id, StringComparison.Ordinal))
                    {
                        _selectedAccount = rows[i];
                        break;
                    }
                }

                RaisePropertyChanged("SelectedAccount");
            }
            finally
            {
                _syncingSelection = false;
            }

            UpdateCurrentFlags();
            for (int i = 0; i < rows.Count; i++)
            {
                Task load = LoadAvatarAsync(rows[i]);
                if (rows[i].IsMicrosoft && !rows[i].CapesLoaded)
                {
                    Task capes = LoadCapesAsync(rows[i]);
                }

                rows[i].CapeChanged = option =>
                {
                    var ignored = ApplyCapeAsync(rows[i], option);
                };
            }
        }

        private void UpdateCurrentFlags()
        {
            IAccount selected = _accounts.SelectedAccount;
            for (int i = 0; i < _accountsList.Count; i++)
            {
                _accountsList[i].SetCurrent(selected != null
                    && string.Equals(_accountsList[i].Account.Id, selected.Id, StringComparison.Ordinal));
            }
        }

        private async Task LoadAvatarAsync(AccountRow row)
        {
            try
            {
                byte[] png = await AccountAvatarLoader.LoadAsync(_avatarService, _imageDecoder, row.Account).ConfigureAwait(false);
                if (png != null && png.Length > 0)
                {
                    RunOnUi(() => row.SetAvatar(png));
                }
            }
            catch (Exception)
            {
            }
        }

        public async Task UploadGameSkinAsync(AccountRow row)
        {
            if (row == null || _filePicker == null || !(_imageDecoder is ISkinImageDecoder decoder) || _isSkinBusy)
            {
                return;
            }

            if (row.Account.Kind != AccountKind.Microsoft)
            {
                return;
            }

            try
            {
                string path = await _filePicker.PickFileAsync(L.Versions.IconFileFilter).ConfigureAwait(true);
                if (string.IsNullOrEmpty(path))
                {
                    return;
                }

                SetSkinBusy(true);
                await _skinChangeService.UploadPickedFileAsync(row.Account, path, decoder, CancellationToken.None).ConfigureAwait(false);
                _avatarService.ClearCache(row.Account);
                byte[] avatar = await AccountAvatarLoader.LoadAsync(_avatarService, _imageDecoder, row.Account, true).ConfigureAwait(false);
                if (avatar != null && avatar.Length > 0)
                {
                    RunOnUi(() => row.SetAvatar(avatar));
                }

                Notify(L.AccountsUi.SkinUploadDone);
                if (_editingSkinRow != null && ReferenceEquals(_editingSkinRow.Account, row.Account))
                {
                    await RefreshSkinPreviewAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                SetSkinBusy(false);
            }
        }

        private async Task LoadCapesAsync(AccountRow row)
        {
            if (row == null || row.Account.Kind != AccountKind.Microsoft)
            {
                return;
            }

            var microsoft = row.Account as MicrosoftAccount;
            if (microsoft == null || string.IsNullOrEmpty(microsoft.AccessToken) || microsoft.NeedsRefresh)
            {
                return;
            }

            try
            {
                IList<CapeInfo> capes = await _skinChangeService.ListMicrosoftCapesAsync(microsoft.AccessToken, CancellationToken.None).ConfigureAwait(false);
                var options = new List<SettingOption> { new SettingOption(string.Empty, () => L.AccountsUi.NoCape) };
                string selectedId = string.Empty;
                for (int i = 0; i < capes.Count; i++)
                {
                    CapeInfo cape = capes[i];
                    options.Add(new SettingOption(cape.Id, () => string.IsNullOrEmpty(cape.Alias) ? cape.Id : cape.Alias));
                    if (cape.IsActive)
                    {
                        selectedId = cape.Id;
                    }
                }

                RunOnUi(() =>
                {
                    row.SetCapes(options, selectedId);
                });
            }
            catch (Exception)
            {
            }
        }

        private async Task ApplyCapeAsync(AccountRow row, SettingOption option)
        {
            if (row == null || option == null)
            {
                return;
            }

            var microsoft = row.Account as MicrosoftAccount;
            if (microsoft == null || string.IsNullOrEmpty(microsoft.AccessToken))
            {
                RunOnUi(row.RevertCape);
                await ShowError(L.AccountsUi.SkinUploadNeedsLogin).ConfigureAwait(false);
                return;
            }

            if (microsoft.NeedsRefresh)
            {
                try
                {
                    await _microsoftAuth.RefreshAsync(microsoft, AccountService.MicrosoftClientId, CancellationToken.None).ConfigureAwait(false);
                    _accounts.Store.Save();
                }
                catch (Exception ex)
                {
                    RunOnUi(row.RevertCape);
                    await ShowError(ex.Message).ConfigureAwait(false);
                    return;
                }
            }

            try
            {
                SetSkinBusy(true);
                await _skinChangeService.SetMicrosoftCapeAsync(microsoft.AccessToken, option.Value, CancellationToken.None).ConfigureAwait(false);
                row.CommitCape(option);
                Notify(L.AccountsUi.CapeUpdated);
            }
            catch (Exception ex)
            {
                RunOnUi(row.RevertCape);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                SetSkinBusy(false);
            }
        }

        private async Task OpenSkinAsync(AccountRow row)
        {
            if (row == null)
            {
                return;
            }

            _editingSkinRow = row;
            _editingOfflineAccount = row.Account as OfflineAccount;
            _previewYaw = 30;
            _previewPitch = 0;
            if (_editingOfflineAccount != null && _offlineSkinModelOptions != null && _offlineSkinModelOptions.Count > 0)
            {
                _selectedOfflineSkinModel = _offlineSkinModelOptions[_editingOfflineAccount.CustomSlim ? 1 : 0];
                RaisePropertyChanged("SelectedOfflineSkinModel");
            }

            RaisePropertyChanged("EditingSkinRow");
            RaisePropertyChanged("IsSkinDialogOffline");
            RaisePropertyChanged("IsSkinDialogMicrosoft");
            RaisePropertyChanged("IsSkinDialogYggdrasil");
            RaisePropertyChanged("IsSkinDialogOnline");
            IsSkinDialogOpen = true;
            await RefreshSkinPreviewAsync().ConfigureAwait(false);
        }

        private async Task RefreshSkinAsync(AccountRow row)
        {
            if (row == null || _isSkinBusy)
            {
                return;
            }

            try
            {
                SetSkinBusy(true);
                _avatarService.ClearCache(row.Account);
                byte[] avatar = await AccountAvatarLoader.LoadAsync(_avatarService, _imageDecoder, row.Account, true).ConfigureAwait(false);
                if (avatar != null && avatar.Length > 0)
                {
                    RunOnUi(() => row.SetAvatar(avatar));
                }

                await RefreshSkinPreviewAsync().ConfigureAwait(false);
                Notify(L.AccountsUi.SkinUpdated);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                SetSkinBusy(false);
            }
        }

        private void OpenSkinSite(AccountRow row)
        {
            var yggdrasil = row == null ? null : row.Account as YggdrasilAccount;
            if (yggdrasil != null && !string.IsNullOrEmpty(yggdrasil.WebsiteUrl))
            {
                _shell.OpenUrl(yggdrasil.WebsiteUrl);
            }
        }

        private async Task PickOfflineSkinAsync()
        {
            if (_editingOfflineAccount == null || _filePicker == null || !(_imageDecoder is ISkinImageDecoder))
            {
                return;
            }

            try
            {
                string path = await _filePicker.PickFileAsync(L.Versions.IconFileFilter).ConfigureAwait(true);
                if (string.IsNullOrEmpty(path))
                {
                    return;
                }

                SetSkinBusy(true);
                bool slim = _selectedOfflineSkinModel != null && string.Equals(_selectedOfflineSkinModel.Value, "slim", StringComparison.Ordinal);
                await _offlineSkinStore.ImportAsync(_editingOfflineAccount, path, slim, CancellationToken.None).ConfigureAwait(false);
                _accounts.Store.Save();
                await RefreshSkinPreviewAsync().ConfigureAwait(false);
                Notify(L.AccountsUi.SkinUpdated);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                SetSkinBusy(false);
            }
        }

        private void ClearOfflineSkin()
        {
            if (_editingOfflineAccount == null)
            {
                return;
            }

            _offlineSkinStore.ClearCustomSkin(_editingOfflineAccount);
            _accounts.Store.Save();
            var ignored = RefreshSkinPreviewAsync();
        }

        private void CloseSkinDialog()
        {
            IsSkinDialogOpen = false;
        }

        private async Task RefreshSkinPreviewAsync()
        {
            if (_editingSkinRow == null || !(_imageDecoder is ISkinImageDecoder decoder))
            {
                return;
            }

            try
            {
                byte[] source = null;
                bool slim = false;
                if (_editingOfflineAccount != null)
                {
                    if (!string.IsNullOrEmpty(_editingOfflineAccount.CustomSkinPath))
                    {
                        source = await _offlineSkinStore.ReadCustomSkinAsync(_editingOfflineAccount, CancellationToken.None).ConfigureAwait(false);
                    }

                    slim = _selectedOfflineSkinModel != null
                        ? string.Equals(_selectedOfflineSkinModel.Value, "slim", StringComparison.Ordinal)
                        : _editingOfflineAccount.CustomSlim;
                }
                else
                {
                    source = await _avatarService.GetAvatarAsync(_editingSkinRow.Account, CancellationToken.None).ConfigureAwait(false);
                    slim = await decoder.DetectSlimAsync(source).ConfigureAwait(false);
                }

                SkinPreviewFrame frame = await decoder.DecodeForPreviewAsync(source, slim, 4, _previewYaw, _previewPitch).ConfigureAwait(false);
                byte[] png = await decoder.EncodePreviewAsync(frame).ConfigureAwait(false);
                RunOnUi(() => SkinPreview = png);
            }
            catch (Exception)
            {
            }
        }

        public void RotateSkinPreview(double deltaX, double deltaY)
        {
            if (!IsSkinDialogOpen)
            {
                return;
            }

            _previewYaw = (_previewYaw + deltaX * 1.5) % 360;
            _previewPitch = Math.Max(-30, Math.Min(30, _previewPitch + deltaY));
            var ignored = RefreshSkinPreviewAsync();
        }

        private void CancelMicrosoftLogin()
        {
            CancellationTokenSource cts = _loginCts;
            if (cts != null)
            {
                cts.Cancel();
            }
        }

        private void CancelYggdrasilLogin()
        {
            CancellationTokenSource cts = _yggdrasilCts;
            if (cts != null)
            {
                cts.Cancel();
            }
        }

        private void CopyUserCode()
        {
            DeviceCode code = _activeDeviceCode;
            if (code == null || string.IsNullOrEmpty(code.UserCode))
            {
                return;
            }

            _clipboard.SetText(code.UserCode);
            Notify(L.AccountsUi.CodeCopied);
        }

        private void OpenVerificationPage()
        {
            DeviceCode code = _activeDeviceCode;
            if (code != null && !string.IsNullOrEmpty(code.VerificationUri))
            {
                _shell.OpenUrl(code.VerificationUri);
            }
        }

        private Task ShowError(string message)
        {
            return _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, message);
        }

        public sealed class AccountRow : ViewModelBase
        {
            private byte[] _avatar;
            private bool _isCurrent;

            internal AccountRow(IAccount account, bool needsRelogin)
            {
                if (account == null)
                {
                    throw new ArgumentNullException("account");
                }

                Account = account;
                NeedsRelogin = needsRelogin;
            }

            public IAccount Account { get; private set; }

            public string UserName
            {
                get { return Account.UserName; }
            }

            public string TypeLabel
            {
                get
                {
                    switch (Account.Kind)
                    {
                        case AccountKind.Microsoft:
                            return L.AccountsUi.KindMicrosoft;
                        case AccountKind.Yggdrasil:
                            return L.AccountsUi.KindYggdrasil;
                        default:
                            return L.AccountsUi.KindOffline;
                    }
                }
            }

            public bool NeedsRelogin { get; private set; }

            public bool IsCurrent
            {
                get { return _isCurrent; }
            }

            public void SetCurrent(bool current)
            {
                if (_isCurrent == current)
                {
                    return;
                }

                _isCurrent = current;
                RaisePropertyChanged("IsCurrent");
            }

            public bool IsOffline { get { return Account.Kind == AccountKind.Offline; } }

            public bool IsMicrosoft { get { return Account.Kind == AccountKind.Microsoft; } }

            public bool IsYggdrasil { get { return Account.Kind == AccountKind.Yggdrasil; } }

            public string Initial
            {
                get
                {
                    string name = Account.UserName;
                    return string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
                }
            }

            public byte[] Avatar
            {
                get { return _avatar; }
            }

            public bool HasAvatar
            {
                get { return _avatar != null && _avatar.Length > 0; }
            }

            public IList<SettingOption> CapeOptions { get; private set; } = new List<SettingOption>();
            public bool CapesLoaded { get; private set; }
            public bool HasCapes { get { return CapeOptions.Count > 1; } }

            private SettingOption _selectedCape;
            private SettingOption _lastCommittedCape;

            public Action<SettingOption> CapeChanged { get; set; }

            public SettingOption SelectedCape
            {
                get { return _selectedCape; }
                set
                {
                    if (value == null || ReferenceEquals(_selectedCape, value))
                    {
                        return;
                    }

                    _selectedCape = value;
                    RaisePropertyChanged("SelectedCape");
                    CapeChanged?.Invoke(value);
                }
            }

            public void CommitCape(SettingOption option)
            {
                _lastCommittedCape = option;
            }

            public void RevertCape()
            {
                if (_lastCommittedCape == null || ReferenceEquals(_selectedCape, _lastCommittedCape))
                {
                    return;
                }

                _selectedCape = _lastCommittedCape;
                RaisePropertyChanged("SelectedCape");
            }

            public void SetCapes(IList<SettingOption> options, string selectedId)
            {
                CapeOptions = options;
                CapesLoaded = true;
                for (int i = 0; i < options.Count; i++)
                {
                    if (string.Equals(options[i].Value, selectedId, StringComparison.Ordinal))
                    {
                        _selectedCape = options[i];
                        break;
                    }
                }

                if (_selectedCape == null && options.Count > 0)
                {
                    _selectedCape = options[0];
                }

                _lastCommittedCape = _selectedCape;

                RaisePropertyChanged("CapeOptions");
                RaisePropertyChanged("HasCapes");
                RaisePropertyChanged("CapesLoaded");
                RaisePropertyChanged("SelectedCape");
            }

            public void SetAvatar(byte[] png)
            {
                _avatar = png;
                RaisePropertyChanged("Avatar");
                RaisePropertyChanged("HasAvatar");
            }
        }
    }
}
