using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Accounts
{
    // 账户页编排：列表维护 + 离线/微软（设备代码）/外置三种添加流程
    public sealed class AccountsViewModel : LocalizedViewModelBase
    {
        private readonly AccountService _accounts;
        private readonly MicrosoftAuth _microsoftAuth;
        private readonly YggdrasilAuth _yggdrasilAuth;
        private readonly IAvatarService _avatarService;
        private readonly IImageDecoder _imageDecoder;
        private readonly IShellService _shell;
        private readonly IDialogService _dialogs;

        private List<AccountRow> _accountsList = new List<AccountRow>();
        private AccountRow _selectedAccount;
        private bool _syncingSelection;
        private string _offlineName = string.Empty;
        private string _yggdrasilBaseUrl = string.Empty;
        private string _yggdrasilUserName = string.Empty;
        private string _yggdrasilPassword = string.Empty;
        private bool _showMicrosoftGuide;
        private bool _isWaitingDeviceCode;
        private DeviceCode _activeDeviceCode;
        private string _microsoftStatusText = string.Empty;
        private string _statusText;
        private CancellationTokenSource _loginCts;

        public AccountsViewModel(
            IUiDispatcher dispatcher,
            AccountService accounts,
            MicrosoftAuth microsoftAuth,
            YggdrasilAuth yggdrasilAuth,
            IAvatarService avatarService,
            IImageDecoder imageDecoder,
            IShellService shell,
            IDialogService dialogs)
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
            _dialogs = dialogs;

            DeleteAccountCommand = new AsyncRelayCommand(parameter => DeleteAccountAsync((AccountRow)parameter), null);
            AddOfflineCommand = new AsyncRelayCommand(AddOfflineAsync, null);
            AddMicrosoftCommand = new AsyncRelayCommand(AddMicrosoftAsync, () => !_isWaitingDeviceCode);
            CancelMicrosoftCommand = new RelayCommand(CancelMicrosoftLogin, () => _isWaitingDeviceCode);
            OpenVerificationCommand = new RelayCommand(OpenVerificationPage, () => _activeDeviceCode != null);
            AddYggdrasilCommand = new AsyncRelayCommand(AddYggdrasilAsync, null);

            _statusText = L.App.StatusReady;
            _accounts.Store.Changed += OnStoreChanged;
            RefreshAccounts();
        }

        public AsyncRelayCommand DeleteAccountCommand { get; private set; }

        public AsyncRelayCommand AddOfflineCommand { get; private set; }

        public AsyncRelayCommand AddMicrosoftCommand { get; private set; }

        public RelayCommand CancelMicrosoftCommand { get; private set; }

        public RelayCommand OpenVerificationCommand { get; private set; }

        public AsyncRelayCommand AddYggdrasilCommand { get; private set; }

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

        public string MicrosoftGuideText
        {
            get { return L.AccountsUi.MicrosoftGuide; }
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

        // 经 View 的 PasswordChanged 事件写入；PasswordBox.Password 不能绑定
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

        public bool ShowMicrosoftGuide
        {
            get { return _showMicrosoftGuide; }
            private set
            {
                if (_showMicrosoftGuide == value)
                {
                    return;
                }

                _showMicrosoftGuide = value;
                RaisePropertyChanged("ShowMicrosoftGuide");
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

        public async Task AddOfflineAsync()
        {
            string name = (_offlineName ?? string.Empty).Trim();
            if (!OfflineAccount.IsValidName(name))
            {
                await ShowError(L.Accounts.Offline.InvalidName).ConfigureAwait(false);
                return;
            }

            try
            {
                _accounts.Store.Add(new OfflineAccount(name));
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
                return;
            }

            OfflineName = string.Empty;
            StatusText = string.Format(L.AccountsUi.Added, name);
        }

        public async Task AddMicrosoftAsync()
        {
            if (_isWaitingDeviceCode)
            {
                return;
            }

            string clientId = _accounts.MicrosoftClientId;
            if (clientId.Length == 0)
            {
                ShowMicrosoftGuide = true;
                return;
            }

            ShowMicrosoftGuide = false;
            IsWaitingDeviceCode = true;
            MicrosoftStatusText = string.Empty;
            _loginCts = new CancellationTokenSource();
            try
            {
                DeviceCode code = await _microsoftAuth.BeginAsync(clientId, _loginCts.Token).ConfigureAwait(false);
                ActiveDeviceCode = code;
                var status = new Progress<string>(text => MicrosoftStatusText = text);
                MicrosoftAccount account = await _microsoftAuth.CompleteAsync(code, status, _loginCts.Token).ConfigureAwait(false);
                _accounts.Store.Add(account);
                StatusText = string.Format(L.AccountsUi.Added, account.UserName);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                // AccountAuthException.Message 已是面向用户的词条
                StatusText = ex.Message;
            }
            finally
            {
                _loginCts = null;
                ActiveDeviceCode = null;
                MicrosoftStatusText = string.Empty;
                IsWaitingDeviceCode = false;
            }
        }

        public async Task AddYggdrasilAsync()
        {
            string baseUrl = (_yggdrasilBaseUrl ?? string.Empty).Trim();
            string userName = (_yggdrasilUserName ?? string.Empty).Trim();
            if (baseUrl.Length == 0 || userName.Length == 0 || string.IsNullOrEmpty(_yggdrasilPassword))
            {
                await ShowError(L.Accounts.Yggdrasil.EmptyInput).ConfigureAwait(false);
                return;
            }

            try
            {
                YggdrasilAccount account = await _yggdrasilAuth.LoginAsync(baseUrl, userName, _yggdrasilPassword, CancellationToken.None).ConfigureAwait(false);
                YggdrasilPassword = string.Empty;
                _accounts.Store.Add(account);
                StatusText = string.Format(L.AccountsUi.Added, account.UserName);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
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

            if (_accounts.Store.Remove(row.Account.Id))
            {
                StatusText = string.Format(L.AccountsUi.Removed, row.UserName);
            }
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("ListSectionLabel");
            RaisePropertyChanged("EmptyHintLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("ReloginLabel");
            RaisePropertyChanged("ExpiredBadgeLabel");
            RaisePropertyChanged("OfflineSectionLabel");
            RaisePropertyChanged("OfflineNameLabel");
            RaisePropertyChanged("OfflineAddLabel");
            RaisePropertyChanged("MicrosoftSectionLabel");
            RaisePropertyChanged("MicrosoftGuideText");
            RaisePropertyChanged("MicrosoftStartLabel");
            RaisePropertyChanged("DeviceCodeTitleLabel");
            RaisePropertyChanged("DeviceCodeHintLabel");
            RaisePropertyChanged("UserCodeLabel");
            RaisePropertyChanged("OpenVerificationLabel");
            RaisePropertyChanged("MicrosoftCancelLabel");
            RaisePropertyChanged("YggdrasilSectionLabel");
            RaisePropertyChanged("BaseUrlLabel");
            RaisePropertyChanged("UserNameLabel");
            RaisePropertyChanged("PasswordLabel");
            RaisePropertyChanged("YggdrasilAddLabel");
            RaisePropertyChanged("StatusText");
            RefreshAccounts();
        }

        private void OnStoreChanged()
        {
            RefreshAccounts();
        }

        private void RefreshAccounts()
        {
            IList<IAccount> accounts = _accounts.Store.List();
            var rows = new List<AccountRow>(accounts.Count);
            for (int i = 0; i < accounts.Count; i++)
            {
                rows.Add(new AccountRow(accounts[i]));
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

            for (int i = 0; i < rows.Count; i++)
            {
                Task load = LoadAvatarAsync(rows[i]);
            }
        }

        private async Task LoadAvatarAsync(AccountRow row)
        {
            try
            {
                byte[] source = await _avatarService.GetAvatarAsync(row.Account, CancellationToken.None).ConfigureAwait(false);
                if (source == null || source.Length == 0)
                {
                    return;
                }

                byte[] png = await _imageDecoder.DecodeAsync(source, 64).ConfigureAwait(false);
                if (png != null && png.Length > 0)
                {
                    row.SetAvatar(png);
                }
            }
            catch (Exception)
            {
            }
        }

        private void CancelMicrosoftLogin()
        {
            CancellationTokenSource cts = _loginCts;
            if (cts != null)
            {
                cts.Cancel();
            }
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

            internal AccountRow(IAccount account)
            {
                if (account == null)
                {
                    throw new ArgumentNullException("account");
                }

                Account = account;
                var microsoft = account as MicrosoftAccount;
                NeedsRelogin = microsoft != null && microsoft.NeedsRefresh;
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

            public byte[] Avatar
            {
                get { return _avatar; }
            }

            public bool HasAvatar
            {
                get { return _avatar != null && _avatar.Length > 0; }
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
