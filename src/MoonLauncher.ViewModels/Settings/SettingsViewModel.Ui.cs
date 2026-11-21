using System;
using System.Collections.Generic;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private const string MotionFullValue = "full";
        private const string MotionReducedValue = "reduced";

        private AccountService _accountService;
        private bool _isAccountDialogOpen;
        private IList<AccountOption> _accountOptions = new List<AccountOption>();
        private IList<MirrorRow> _customMirrors = new List<MirrorRow>();
        private bool _isMirrorDialogOpen;
        private string _mirrorName = string.Empty;
        private string _mirrorUrl = string.Empty;
        private bool _hasMirrorUrlError;
        private string _motionMode = MotionFullValue;
        private bool _glowEnabled = true;
        private bool _blurEnabled = true;

        public RelayCommand BackToMoreCommand { get; private set; }

        public RelayCommand SelectFullMotionCommand { get; private set; }

        public RelayCommand SelectReducedMotionCommand { get; private set; }

        public RelayCommand ResetAppearanceCommand { get; private set; }

        public string HeadTitle { get { return IsCommonMode ? L.SettingsUi.CommonTitle : L.SettingsUi.AdvancedTitle; } }
        public string HeadSubtitle { get { return IsCommonMode ? L.SettingsUi.CommonSubtitle : L.SettingsUi.AdvancedSubtitle; } }
        public string AccountNone { get { return L.SettingsUi.AccountNone; } }
        public string MemoryText { get { return MemoryMb + " MB"; } }

        public IList<JavaRuntimeOption> JavaRuntimeItems
        {
            get
            {
                var items = new List<JavaRuntimeOption>();
                for (int i = 0; i < JavaRuntimes.Count; i++)
                {
                    if (!string.IsNullOrEmpty(JavaRuntimes[i].Path))
                    {
                        items.Add(JavaRuntimes[i]);
                    }
                }

                return items;
            }
        }
        public string SaveHint { get { return L.SettingsUi.SaveHint; } }
        public string SaveDone { get { return L.SettingsUi.SaveDone; } }
        public string CommonTitle { get { return L.SettingsUi.CommonTitle; } }
        public string CommonSubtitle { get { return L.SettingsUi.CommonSubtitle; } }
        public string AdvancedTitle { get { return L.SettingsUi.AdvancedTitle; } }
        public string AdvancedSubtitle { get { return L.SettingsUi.AdvancedSubtitle; } }
        public string BackToMore { get { return L.SettingsUi.BackToMore; } }
        public string BasicLaunchTitle { get { return L.SettingsUi.BasicLaunchTitle; } }
        public string IsolationHint { get { return L.SettingsUi.IsolationHint; } }
        public string AfterLaunchHint { get { return L.SettingsUi.AfterLaunchHint; } }
        public string AutoMemoryHint { get { return L.SettingsUi.AutoMemoryHint; } }
        public string WindowSizeLabel { get { return L.SettingsUi.WindowSizeLabel; } }
        public string WindowSizeHint { get { return L.SettingsUi.WindowSizeHint; } }
        public string WindowTitleHint { get { return L.SettingsUi.WindowTitleHint; } }
        public string WindowTitleNote { get { return L.SettingsUi.WindowTitleNote; } }
        public string GameSourceHint { get { return L.SettingsUi.GameSourceHint; } }
        public string ModSourceHint { get { return L.SettingsUi.ModSourceHint; } }
        public string SpeedLimitHint { get { return L.SettingsUi.SpeedLimitHint; } }
        public string AccountTitle { get { return L.SettingsUi.AccountTitle; } }
        public string AccountManage { get { return L.SettingsUi.AccountManage; } }
        public string AccountLead { get { return L.SettingsUi.AccountLead; } }
        public string AppearanceLead { get { return L.SettingsUi.AppearanceLead; } }
        public string MotionLabel { get { return L.SettingsUi.MotionLabel; } }
        public string MotionHint { get { return L.SettingsUi.MotionHint; } }
        public string MotionFull { get { return L.SettingsUi.MotionFull; } }
        public string MotionReduced { get { return L.SettingsUi.MotionReduced; } }
        public string GlowLabel { get { return L.SettingsUi.GlowLabel; } }
        public string GlowHint { get { return L.SettingsUi.GlowHint; } }
        public string BlurLabel { get { return L.SettingsUi.BlurLabel; } }
        public string BlurHint { get { return L.SettingsUi.BlurHint; } }
        public string AppearanceReset { get { return L.SettingsUi.AppearanceReset; } }
        public string UpdateStatusLabel { get { return L.SettingsUi.UpdateStatusLabel; } }
        public string UpdateAutoCheckHint { get { return L.SettingsUi.UpdateAutoCheckHint; } }
        public string JavaLead { get { return L.SettingsUi.JavaLead; } }
        public string JavaGlobalHint { get { return L.SettingsUi.JavaGlobalHint; } }
        public string JavaBits64 { get { return L.SettingsUi.JavaBits64; } }
        public string JavaSourceScan { get { return L.SettingsUi.JavaSourceScan; } }
        public string ArgumentsTitle { get { return L.SettingsUi.ArgumentsTitle; } }
        public string ArgumentsLead { get { return L.SettingsUi.ArgumentsLead; } }
        public string JvmPlaceholder { get { return L.SettingsUi.JvmPlaceholder; } }
        public string GamePlaceholder { get { return L.SettingsUi.GamePlaceholder; } }
        public string ArgumentsWarning { get { return L.SettingsUi.ArgumentsWarning; } }
        public string MirrorsTitle { get { return L.SettingsUi.MirrorsTitle; } }
        public string MirrorsLead { get { return L.SettingsUi.MirrorsLead; } }
        public string MirrorsHint { get { return L.SettingsUi.MirrorsHint; } }
        public string MirrorsAdd { get { return L.SettingsUi.MirrorsAdd; } }
        public string MirrorsBmclapiDesc { get { return L.SettingsUi.MirrorsBmclapiDesc; } }
        public string MirrorsMcimDesc { get { return L.SettingsUi.MirrorsMcimDesc; } }
        public string MirrorsCustomTag { get { return L.SettingsUi.MirrorsCustomTag; } }
        public string ApiClientIdHint { get { return L.SettingsUi.ApiClientIdHint; } }
        public string ApiClientIdPlaceholder { get { return L.SettingsUi.ApiClientIdPlaceholder; } }
        public string ApiCurseforgeKeyPlaceholder { get { return L.SettingsUi.ApiCurseforgeKeyPlaceholder; } }
        public string ApiCurseforgeKeyHint { get { return L.SettingsUi.ApiCurseforgeKeyHint; } }
        public string ApiPrivacyNote { get { return L.SettingsUi.ApiPrivacyNote; } }

        public string MotionMode { get { return _motionMode; } }
        public bool IsMotionFull { get { return _motionMode == MotionFullValue; } }
        public bool IsMotionReduced { get { return _motionMode == MotionReducedValue; } }

        public bool GlowEnabled
        {
            get { return _glowEnabled; }
            set
            {
                if (_glowEnabled == value)
                {
                    return;
                }

                _glowEnabled = value;
                RaisePropertyChanged("GlowEnabled");
                _settings.Set("ui.glow", value);
            }
        }

        public bool BlurEnabled
        {
            get { return _blurEnabled; }
            set
            {
                if (_blurEnabled == value)
                {
                    return;
                }

                _blurEnabled = value;
                RaisePropertyChanged("BlurEnabled");
                _settings.Set("ui.blur", value);
            }
        }

        public bool HasAccount { get { return _accountService != null && _accountService.SelectedAccount != null; } }

        public string AccountName
        {
            get
            {
                IAccount account = _accountService == null ? null : _accountService.SelectedAccount;
                return account == null ? L.SettingsUi.AccountNone : account.UserName;
            }
        }

        public string AccountTypeLabel
        {
            get
            {
                IAccount account = _accountService == null ? null : _accountService.SelectedAccount;
                if (account == null)
                {
                    return string.Empty;
                }

                switch (account.Kind)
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

        public bool IsAccountDialogOpen
        {
            get { return _isAccountDialogOpen; }
            private set
            {
                if (_isAccountDialogOpen == value)
                {
                    return;
                }

                _isAccountDialogOpen = value;
                RaisePropertyChanged("IsAccountDialogOpen");
            }
        }

        public IList<AccountOption> AccountOptions
        {
            get { return _accountOptions; }
            private set
            {
                _accountOptions = value ?? new List<AccountOption>();
                RaisePropertyChanged("AccountOptions");
                RaisePropertyChanged("HasAccountOptions");
            }
        }

        public bool HasAccountOptions
        {
            get { return _accountOptions.Count > 0; }
        }

        public string AccountDialogTitle { get { return L.SettingsUi.AccountDialogTitle; } }
        public string AccountDialogNote { get { return L.SettingsUi.AccountDialogNote; } }
        public string AccountDialogEmpty { get { return L.SettingsUi.AccountDialogEmpty; } }
        public string AccountDialogDone { get { return L.Ui.CommonDone; } }

        public void OpenAccountDialog()
        {
            RefreshAccountOptions();
            IsAccountDialogOpen = true;
        }

        public void CloseAccountDialog()
        {
            IsAccountDialogOpen = false;
        }

        private void SelectAccountOption(AccountOption option)
        {
            if (option == null || _accountService == null)
            {
                return;
            }

            _accountService.SelectedAccount = option.Account;
            RefreshAccountOptions();
            RaisePropertyChanged("AccountName");
            RaisePropertyChanged("AccountTypeLabel");
            RaisePropertyChanged("HasAccount");
        }

        private void RefreshAccountOptions()
        {
            var options = new List<AccountOption>();
            if (_accountService != null)
            {
                IAccount selected = _accountService.SelectedAccount;
                IList<IAccount> accounts = _accountService.Store.List();
                for (int i = 0; i < accounts.Count; i++)
                {
                    options.Add(new AccountOption(accounts[i], ReferenceEquals(accounts[i], selected)));
                }
            }

            AccountOptions = options;
        }

        public sealed class AccountOption
        {
            internal AccountOption(IAccount account, bool isSelected)
            {
                Account = account;
                IsSelected = isSelected;
            }

            internal IAccount Account { get; private set; }

            public string Name
            {
                get { return Account == null ? string.Empty : Account.UserName; }
            }

            public string TypeLabel
            {
                get
                {
                    if (Account == null)
                    {
                        return string.Empty;
                    }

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

            public bool IsSelected { get; private set; }

            public string Initial
            {
                get
                {
                    string name = Name;
                    return string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
                }
            }

            public bool IsOffline
            {
                get { return Account == null || Account.Kind == AccountKind.Offline; }
            }

            public bool IsMicrosoft
            {
                get { return Account != null && Account.Kind == AccountKind.Microsoft; }
            }

            public bool IsYggdrasil
            {
                get { return Account != null && Account.Kind == AccountKind.Yggdrasil; }
            }

            public string CurrentLabel
            {
                get { return L.SettingsUi.AccountCurrent; }
            }
        }

        public bool IsMirrorDialogOpen
        {
            get { return _isMirrorDialogOpen; }
            private set
            {
                if (_isMirrorDialogOpen == value)
                {
                    return;
                }

                _isMirrorDialogOpen = value;
                RaisePropertyChanged("IsMirrorDialogOpen");
            }
        }

        public string MirrorName
        {
            get { return _mirrorName; }
            set
            {
                if (string.Equals(_mirrorName, value, StringComparison.Ordinal))
                {
                    return;
                }

                _mirrorName = value ?? string.Empty;
                RaisePropertyChanged("MirrorName");
            }
        }

        public string MirrorUrl
        {
            get { return _mirrorUrl; }
            set
            {
                if (string.Equals(_mirrorUrl, value, StringComparison.Ordinal))
                {
                    return;
                }

                _mirrorUrl = value ?? string.Empty;
                _hasMirrorUrlError = false;
                RaisePropertyChanged("MirrorUrl");
                RaisePropertyChanged("HasMirrorUrlError");
            }
        }

        public bool HasMirrorUrlError
        {
            get { return _hasMirrorUrlError; }
            private set
            {
                if (_hasMirrorUrlError == value)
                {
                    return;
                }

                _hasMirrorUrlError = value;
                RaisePropertyChanged("HasMirrorUrlError");
            }
        }

        public IList<MirrorRow> CustomMirrors
        {
            get { return _customMirrors; }
            private set
            {
                _customMirrors = value ?? new List<MirrorRow>();
                RaisePropertyChanged("CustomMirrors");
                RaisePropertyChanged("HasCustomMirrors");
            }
        }

        public bool HasCustomMirrors
        {
            get { return _customMirrors.Count > 0; }
        }

        public string MirrorDialogTitle { get { return L.SettingsUi.MirrorDialogTitle; } }
        public string MirrorNameLabelText { get { return L.SettingsUi.MirrorNameLabel; } }
        public string MirrorNamePlaceholderText { get { return L.SettingsUi.MirrorNamePlaceholder; } }
        public string MirrorUrlLabelText { get { return L.SettingsUi.MirrorUrlLabel; } }
        public string MirrorUrlPlaceholderText { get { return L.SettingsUi.MirrorUrlPlaceholder; } }
        public string MirrorNoteText { get { return L.SettingsUi.MirrorNote; } }
        public string MirrorErrorText { get { return L.SettingsUi.MirrorError; } }
        public string MirrorAddLabel { get { return L.SettingsUi.MirrorConfirm; } }
        public string MirrorCancelLabel { get { return L.Ui.CommonCancel; } }

        public Action<string> ToastRequested { get; set; }

        public void OpenMirrorDialog()
        {
            MirrorName = string.Empty;
            MirrorUrl = string.Empty;
            HasMirrorUrlError = false;
            RefreshCustomMirrors();
            IsMirrorDialogOpen = true;
        }

        public void CloseMirrorDialog()
        {
            IsMirrorDialogOpen = false;
        }

        public void ConfirmMirror()
        {
            string url = (MirrorUrl ?? string.Empty).Trim();
            Uri parsed;
            if (!Uri.TryCreate(url, UriKind.Absolute, out parsed)
                || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            {
                HasMirrorUrlError = true;
                return;
            }

            string name = (MirrorName ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                name = L.SettingsUi.MirrorFallbackName;
            }

            IList<CustomMirror> mirrors = CustomMirrorStore.Read(_settings);
            mirrors.Add(new CustomMirror { Name = name, Url = url });
            CustomMirrorStore.Save(_settings, mirrors);
            RefreshCustomMirrors();
            IsMirrorDialogOpen = false;
            if (ToastRequested != null)
            {
                ToastRequested(string.Format(L.SettingsUi.MirrorAddedToast, name));
            }
        }

        private void RefreshCustomMirrors()
        {
            var rows = new List<MirrorRow>();
            IList<CustomMirror> mirrors = CustomMirrorStore.Read(_settings);
            for (int i = 0; i < mirrors.Count; i++)
            {
                rows.Add(new MirrorRow(L.SettingsUi.MirrorsCustomTag, mirrors[i], OnMirrorEnabledChanged));
            }

            CustomMirrors = rows;
        }

        private void OnMirrorEnabledChanged(MirrorRow row, bool enabled)
        {
            IList<CustomMirror> mirrors = CustomMirrorStore.Read(_settings);
            for (int i = 0; i < mirrors.Count; i++)
            {
                if (string.Equals(mirrors[i].Url, row.Url, StringComparison.Ordinal)
                    && string.Equals(mirrors[i].Name, row.Name, StringComparison.Ordinal))
                {
                    mirrors[i].Enabled = enabled;
                }
            }

            CustomMirrorStore.Save(_settings, mirrors);
        }

        public sealed class MirrorRow
        {
            private readonly Action<MirrorRow, bool> _enabledChanged;

            internal MirrorRow(string tag, CustomMirror mirror, Action<MirrorRow, bool> enabledChanged)
            {
                Tag = tag;
                Mirror = mirror;
                _enabledChanged = enabledChanged;
            }

            public bool Enabled
            {
                get { return Mirror != null && Mirror.Enabled; }
                set
                {
                    if (Mirror == null || Mirror.Enabled == value)
                    {
                        return;
                    }

                    Mirror.Enabled = value;
                    if (_enabledChanged != null)
                    {
                        _enabledChanged(this, value);
                    }
                }
            }

            public string Url
            {
                get { return Mirror == null ? string.Empty : Mirror.Url; }
            }

            internal CustomMirror Mirror { get; private set; }

            public string Tag { get; private set; }

            public string Name
            {
                get { return Mirror == null ? string.Empty : Mirror.Name; }
            }

            public string Host
            {
                get
                {
                    if (Mirror == null || string.IsNullOrEmpty(Mirror.Url))
                    {
                        return string.Empty;
                    }

                    Uri parsed;
                    return Uri.TryCreate(Mirror.Url, UriKind.Absolute, out parsed) ? parsed.Host : Mirror.Url;
                }
            }
        }

        public bool IsNewAccountDialogOpen
        {
            get { return _isNewAccountDialogOpen; }
            private set
            {
                if (_isNewAccountDialogOpen == value)
                {
                    return;
                }

                _isNewAccountDialogOpen = value;
                RaisePropertyChanged("IsNewAccountDialogOpen");
            }
        }

        public string NewAccountName
        {
            get { return _newAccountName; }
            set
            {
                if (string.Equals(_newAccountName, value, StringComparison.Ordinal))
                {
                    return;
                }

                _newAccountName = value ?? string.Empty;
                _hasNewAccountError = false;
                RaisePropertyChanged("NewAccountName");
                RaisePropertyChanged("HasNewAccountError");
            }
        }

        public bool HasNewAccountError
        {
            get { return _hasNewAccountError; }
            private set
            {
                if (_hasNewAccountError == value)
                {
                    return;
                }

                _hasNewAccountError = value;
                RaisePropertyChanged("HasNewAccountError");
            }
        }

        public string NewAccountTitle { get { return L.SettingsUi.AccountNewTitle; } }
        public string NewAccountNameLabelText { get { return L.SettingsUi.AccountNewNameLabel; } }
        public string NewAccountNamePlaceholderText { get { return L.SettingsUi.AccountNewNamePlaceholder; } }
        public string NewAccountHintText { get { return L.SettingsUi.AccountNewHint; } }
        public string NewAccountConfirmText { get { return L.SettingsUi.AccountNewConfirm; } }
        public string NewAccountCancelText { get { return L.Ui.CommonCancel; } }
        public string NewAccountErrorText { get { return L.Accounts.Offline.InvalidName; } }

        public void OpenNewAccountDialog()
        {
            NewAccountName = string.Empty;
            HasNewAccountError = false;
            IsNewAccountDialogOpen = true;
        }

        public void CloseNewAccountDialog()
        {
            IsNewAccountDialogOpen = false;
        }

        public void ConfirmNewAccount()
        {
            string name = (NewAccountName ?? string.Empty).Trim();
            if (!OfflineAccount.IsValidName(name))
            {
                HasNewAccountError = true;
                return;
            }

            if (_accountService == null)
            {
                return;
            }

            var account = new OfflineAccount(name);
            _accountService.Store.Add(account);
            _accountService.SelectedAccount = account;
            RefreshAccountOptions();
            RaisePropertyChanged("AccountName");
            RaisePropertyChanged("AccountTypeLabel");
            RaisePropertyChanged("HasAccount");
            IsNewAccountDialogOpen = false;
        }

        public bool IsMirrorDialogOpen
        {
            get { return _isMirrorDialogOpen; }
            private set
            {
                if (_isMirrorDialogOpen == value)
                {
                    return;
                }

                _isMirrorDialogOpen = value;
                RaisePropertyChanged("IsMirrorDialogOpen");
            }
        }

        public string MirrorName
        {
            get { return _mirrorName; }
            set
            {
                if (string.Equals(_mirrorName, value, StringComparison.Ordinal))
                {
                    return;
                }

                _mirrorName = value ?? string.Empty;
                RaisePropertyChanged("MirrorName");
            }
        }

        public string MirrorUrl
        {
            get { return _mirrorUrl; }
            set
            {
                if (string.Equals(_mirrorUrl, value, StringComparison.Ordinal))
                {
                    return;
                }

                _mirrorUrl = value ?? string.Empty;
                _hasMirrorUrlError = false;
                RaisePropertyChanged("MirrorUrl");
                RaisePropertyChanged("HasMirrorUrlError");
            }
        }

        public bool HasMirrorUrlError
        {
            get { return _hasMirrorUrlError; }
            private set
            {
                if (_hasMirrorUrlError == value)
                {
                    return;
                }

                _hasMirrorUrlError = value;
                RaisePropertyChanged("HasMirrorUrlError");
            }
        }

        public IList<MirrorRow> CustomMirrors
        {
            get { return _customMirrors; }
            private set
            {
                _customMirrors = value ?? new List<MirrorRow>();
                RaisePropertyChanged("CustomMirrors");
                RaisePropertyChanged("HasCustomMirrors");
            }
        }

        public bool HasCustomMirrors
        {
            get { return _customMirrors.Count > 0; }
        }

        public string MirrorDialogTitle { get { return L.SettingsUi.MirrorDialogTitle; } }
        public string MirrorNameLabelText { get { return L.SettingsUi.MirrorNameLabel; } }
        public string MirrorNamePlaceholderText { get { return L.SettingsUi.MirrorNamePlaceholder; } }
        public string MirrorUrlLabelText { get { return L.SettingsUi.MirrorUrlLabel; } }
        public string MirrorUrlPlaceholderText { get { return L.SettingsUi.MirrorUrlPlaceholder; } }
        public string MirrorNoteText { get { return L.SettingsUi.MirrorNote; } }
        public string MirrorErrorText { get { return L.SettingsUi.MirrorError; } }
        public string MirrorAddLabel { get { return L.SettingsUi.MirrorConfirm; } }
        public string MirrorCancelLabel { get { return L.Ui.CommonCancel; } }

        public void OpenMirrorDialog()
        {
            MirrorName = string.Empty;
            MirrorUrl = string.Empty;
            HasMirrorUrlError = false;
            RefreshCustomMirrors();
            IsMirrorDialogOpen = true;
        }

        public void CloseMirrorDialog()
        {
            IsMirrorDialogOpen = false;
        }

        public void ConfirmMirror()
        {
            string url = (MirrorUrl ?? string.Empty).Trim();
            Uri parsed;
            if (!Uri.TryCreate(url, UriKind.Absolute, out parsed)
                || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            {
                HasMirrorUrlError = true;
                return;
            }

            string name = (MirrorName ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                name = L.SettingsUi.MirrorFallbackName;
            }

            IList<CustomMirror> mirrors = CustomMirrorStore.Read(_settings);
            mirrors.Add(new CustomMirror { Name = name, Url = url });
            CustomMirrorStore.Save(_settings, mirrors);
            RefreshCustomMirrors();
            IsMirrorDialogOpen = false;
        }

        private void RefreshCustomMirrors()
        {
            var rows = new List<MirrorRow>();
            IList<CustomMirror> mirrors = CustomMirrorStore.Read(_settings);
            for (int i = 0; i < mirrors.Count; i++)
            {
                rows.Add(new MirrorRow(L.SettingsUi.MirrorsCustomTag, mirrors[i]));
            }

            CustomMirrors = rows;
        }

        public sealed class MirrorRow
        {
            internal MirrorRow(string tag, CustomMirror mirror)
            {
                Tag = tag;
                Mirror = mirror;
            }

            internal CustomMirror Mirror { get; private set; }

            public string Tag { get; private set; }

            public string Name
            {
                get { return Mirror == null ? string.Empty : Mirror.Name; }
            }

            public string Host
            {
                get
                {
                    if (Mirror == null || string.IsNullOrEmpty(Mirror.Url))
                    {
                        return string.Empty;
                    }

                    Uri parsed;
                    return Uri.TryCreate(Mirror.Url, UriKind.Absolute, out parsed) ? parsed.Host : Mirror.Url;
                }
            }
        }

        public JavaRuntimeOption SelectedJavaRuntime
        {
            get
            {
                for (int i = 0; i < JavaRuntimes.Count; i++)
                {
                    if (string.Equals(JavaRuntimes[i].Path, JavaPath, StringComparison.Ordinal))
                    {
                        return JavaRuntimes[i];
                    }
                }

                return JavaRuntimes.Count > 0 ? JavaRuntimes[0] : null;
            }
            set
            {
                if (value != null)
                {
                    JavaPath = value.Path;
                    RaisePropertyChanged("SelectedJavaRuntime");
                }
            }
        }

        public bool IsLaunchSection { get { return SelectedSection == "sec-launch"; } }
        public bool IsDownloadSection { get { return SelectedSection == "sec-download"; } }
        public bool IsAccountSection { get { return SelectedSection == "sec-account"; } }
        public bool IsAppearanceSection { get { return SelectedSection == "sec-ui"; } }
        public bool IsUpdateSection { get { return SelectedSection == "sec-update"; } }
        public bool IsJavaSection { get { return SelectedSection == "sec-java"; } }
        public bool IsArgumentsSection { get { return SelectedSection == "sec-args"; } }
        public bool IsMirrorsSection { get { return SelectedSection == "sec-mirrors"; } }
        public bool IsApiSection { get { return SelectedSection == "sec-api"; } }

        private void InitializeUiSettings(AccountService accounts)
        {
            _accountService = accounts;
            RefreshCustomMirrors();
            _motionMode = _settings.GetString("ui.motion", MotionFullValue);
            _glowEnabled = _settings.GetBool("ui.glow", true);
            _blurEnabled = _settings.GetBool("ui.blur", true);

            BackToMoreCommand = new RelayCommand(GoToMore, () => _navigation != null);
            SelectFullMotionCommand = new RelayCommand(() => SetMotion(MotionFullValue), null);
            SelectReducedMotionCommand = new RelayCommand(() => SetMotion(MotionReducedValue), null);
            ResetAppearanceCommand = new RelayCommand(ResetAppearance, null);
        }

        private void OnAccountsChanged()
        {
            RaisePropertyChanged("AccountName");
            RaisePropertyChanged("AccountTypeLabel");
            RaisePropertyChanged("HasAccount");
        }

        private void SetMotion(string mode)
        {
            if (_motionMode == mode)
            {
                return;
            }

            _motionMode = mode;
            RaisePropertyChanged("MotionMode");
            RaisePropertyChanged("IsMotionFull");
            RaisePropertyChanged("IsMotionReduced");
            _settings.Set("ui.motion", mode);
        }

        private void ResetAppearance()
        {
            SetMotion(MotionFullValue);
            GlowEnabled = true;
            BlurEnabled = true;
            Accent = ThemeTokens.AccentMoonlight;
        }

        private void GoToMore()
        {
            if (_navigation != null)
            {
                _navigation.NavigateTo(PageKeys.More);
            }
        }

        private void RefreshUiLabels()
        {
            string[] names =
            {
                "HeadTitle", "HeadSubtitle", "AccountNone", "MemoryText", "JavaRuntimeItems", "SaveHint", "SaveDone", "CommonTitle", "CommonSubtitle", "AdvancedTitle", "AdvancedSubtitle",
                "BackToMore", "BasicLaunchTitle", "IsolationHint", "AfterLaunchHint", "AutoMemoryHint",
                "WindowSizeLabel", "WindowSizeHint", "WindowTitleHint", "WindowTitleNote", "GameSourceHint",
                "ModSourceHint", "SpeedLimitHint", "AccountTitle", "AccountManage", "AccountLead",
                "AppearanceLead", "MotionLabel", "MotionHint", "MotionFull", "MotionReduced", "GlowLabel",
                "GlowHint", "BlurLabel", "BlurHint", "AppearanceReset", "UpdateStatusLabel",
                "UpdateAutoCheckHint", "JavaLead", "JavaGlobalHint", "JavaBits64", "JavaSourceScan",
                "ArgumentsTitle", "ArgumentsLead", "JvmPlaceholder", "GamePlaceholder", "ArgumentsWarning",
                "MirrorsTitle", "MirrorsLead", "MirrorsHint", "MirrorsAdd", "MirrorsBmclapiDesc",
                "MirrorsMcimDesc", "MirrorsCustomTag", "ApiClientIdHint", "ApiClientIdPlaceholder", "ApiCurseforgeKeyPlaceholder",
                "ApiCurseforgeKeyHint", "ApiPrivacyNote"
            };
            for (int i = 0; i < names.Length; i++)
            {
                RaisePropertyChanged(names[i]);
            }
        }
    }
}
