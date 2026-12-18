using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Accounts;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private const string MotionFullValue = "full";
        private const string MotionReducedValue = "reduced";

        private AccountService _accountService;
        private IAvatarService _avatarService;
        private IImageDecoder _imageDecoder;
        private byte[] _accountAvatar;
        private int _avatarLoadSequence;
        private IList<MirrorRow> _customMirrors = new List<MirrorRow>();
        private bool _isMirrorDialogOpen;
        private string _mirrorName = string.Empty;
        private string _mirrorUrl = string.Empty;
        private bool _hasMirrorUrlError;
        private string _motionMode = MotionFullValue;
        private string _themeMode = ThemeTokens.ThemeLightValue;
        private bool _glowEnabled = true;
        private bool _blurEnabled = true;

        public RelayCommand BackToMoreCommand { get; private set; }

        public RelayCommand SelectFullMotionCommand { get; private set; }

        public RelayCommand SelectReducedMotionCommand { get; private set; }

        public RelayCommand SelectLightThemeCommand { get; private set; }

        public RelayCommand SelectDarkThemeCommand { get; private set; }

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
        public string ProxyHint { get { return L.SettingsUi.ProxyHint; } }
        public string AccountTitle { get { return L.SettingsUi.AccountTitle; } }
        public string AccountManage { get { return L.SettingsUi.AccountManage; } }
        public string AccountLead { get { return L.SettingsUi.AccountLead; } }
        public string AppearanceLead { get { return L.SettingsUi.AppearanceLead; } }
        public string ThemeLabel { get { return L.SettingsUi.ThemeLabel; } }
        public string ThemeLight { get { return L.SettingsUi.ThemeLight; } }
        public string ThemeDark { get { return L.SettingsUi.ThemeDark; } }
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
        public string ApiCurseforgeKeyPlaceholder { get { return L.SettingsUi.ApiCurseforgeKeyPlaceholder; } }
        public string ApiCurseforgeKeyHint { get { return L.SettingsUi.ApiCurseforgeKeyHint; } }
        public string ApiPrivacyNote { get { return L.SettingsUi.ApiPrivacyNote; } }

        public string MotionMode { get { return _motionMode; } }
        public bool IsMotionFull { get { return _motionMode == MotionFullValue; } }
        public bool IsMotionReduced { get { return _motionMode == MotionReducedValue; } }

        public string ThemeMode { get { return _themeMode; } }
        public bool IsLightTheme { get { return _themeMode == ThemeTokens.ThemeLightValue; } }
        public bool IsDarkTheme { get { return _themeMode == ThemeTokens.ThemeDarkValue; } }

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

        public byte[] AccountAvatar
        {
            get { return _accountAvatar; }
            private set
            {
                _accountAvatar = value;
                RaisePropertyChanged("AccountAvatar");
                RaisePropertyChanged("HasAccountAvatar");
            }
        }

        public bool HasAccountAvatar
        {
            get { return _accountAvatar != null && _accountAvatar.Length > 0; }
        }

        public bool HasCustomAvatar
        {
            get
            {
                IAccount account = _accountService == null ? null : _accountService.SelectedAccount;
                byte[] avatar = account == null || _avatarService == null ? null : _avatarService.GetCustomAvatar(account);
                return avatar != null && avatar.Length > 0;
            }
        }

        public string ChangeAvatarLabel { get { return L.AccountsUi.ChangeAvatar; } }
        public string ResetAvatarLabel { get { return L.AccountsUi.ResetAvatar; } }
        public string RefreshAvatarLabel { get { return L.AccountsUi.RefreshAvatar; } }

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

        public void DeleteMirror(object parameter)
        {
            MirrorRow row = parameter as MirrorRow;
            if (row == null)
            {
                return;
            }

            IList<CustomMirror> mirrors = CustomMirrorStore.Read(_settings);
            for (int i = mirrors.Count - 1; i >= 0; i--)
            {
                if (string.Equals(mirrors[i].Url, row.Url, StringComparison.Ordinal)
                    && string.Equals(mirrors[i].Name, row.Name, StringComparison.Ordinal))
                {
                    mirrors.RemoveAt(i);
                }
            }

            CustomMirrorStore.Save(_settings, mirrors);
            RefreshCustomMirrors();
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

        private void InitializeUiSettings(AccountService accounts, IAvatarService avatarService, IImageDecoder imageDecoder)
        {
            _accountService = accounts;
            _avatarService = avatarService;
            _imageDecoder = imageDecoder;
            if (_accountService != null)
            {
                _accountService.Store.Changed += OnAccountsChanged;
            }

            if (_avatarService != null)
            {
                _avatarService.Changed += OnAvatarChanged;
            }

            RefreshCustomMirrors();
            _motionMode = _settings.GetString("ui.motion", MotionFullValue);
            _themeMode = _settings.GetString("ui.theme", ThemeTokens.ThemeLightValue);
            if (_themeMode != ThemeTokens.ThemeLightValue && _themeMode != ThemeTokens.ThemeDarkValue)
            {
                _themeMode = ThemeTokens.ThemeLightValue;
            }

            _glowEnabled = _settings.GetBool("ui.glow", true);
            _blurEnabled = _settings.GetBool("ui.blur", true);

            BackToMoreCommand = new RelayCommand(GoToMore, () => _navigation != null);
            SelectFullMotionCommand = new RelayCommand(() => SetMotion(MotionFullValue), null);
            SelectReducedMotionCommand = new RelayCommand(() => SetMotion(MotionReducedValue), null);
            SelectLightThemeCommand = new RelayCommand(() => SetTheme(ThemeTokens.ThemeLightValue), null);
            SelectDarkThemeCommand = new RelayCommand(() => SetTheme(ThemeTokens.ThemeDarkValue), null);
            ResetAppearanceCommand = new RelayCommand(ResetAppearance, null);
            if (_avatarService != null && _imageDecoder != null)
            {
                Task load = LoadAccountAvatarAsync();
            }
        }

        private void OnAccountsChanged()
        {
            RunOnUi(RefreshAccountCard);
        }

        private void RefreshAccountCard()
        {
            RaisePropertyChanged("AccountName");
            RaisePropertyChanged("AccountTypeLabel");
            RaisePropertyChanged("HasAccount");
            RaisePropertyChanged("HasCustomAvatar");
            if (ChangeAccountAvatarCommand != null)
            {
                ChangeAccountAvatarCommand.RaiseCanExecuteChanged();
                ResetAccountAvatarCommand.RaiseCanExecuteChanged();
            }

            if (_avatarService != null && _imageDecoder != null)
            {
                Task load = LoadAccountAvatarAsync();
            }
            else
            {
                AccountAvatar = null;
            }
        }

        private void OnAvatarChanged(IAccount account)
        {
            RunOnUi(() =>
            {
                IAccount selected = _accountService == null ? null : _accountService.SelectedAccount;
                if (account == null || selected == null || !string.Equals(account.Id, selected.Id, StringComparison.Ordinal))
                {
                    return;
                }

                RaisePropertyChanged("HasCustomAvatar");
                ResetAccountAvatarCommand.RaiseCanExecuteChanged();
                Task load = LoadAccountAvatarAsync();
            });
        }

        public async Task ChangeAccountAvatarAsync()
        {
            IAccount account = _accountService == null ? null : _accountService.SelectedAccount;
            if (account == null || _filePicker == null || _avatarService == null || _imageDecoder == null)
            {
                return;
            }

            string path = await _filePicker.PickFileAsync(L.Versions.IconFileFilter).ConfigureAwait(true);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                byte[] source = _avatarService.ReadCustomAvatar(path);
                byte[] avatar = await _imageDecoder.DecodeAsync(source, 256).ConfigureAwait(true);
                if (avatar == null || avatar.Length == 0)
                {
                    NotifyAvatar(L.AccountsUi.AvatarInvalid);
                    return;
                }

                _avatarService.SaveCustomAvatar(account, avatar);
                NotifyAvatar(L.AccountsUi.AvatarUpdated);
            }
            catch (Exception)
            {
                NotifyAvatar(L.AccountsUi.AvatarUpdateFailed);
            }
        }

        private void ResetAccountAvatar()
        {
            IAccount account = _accountService == null ? null : _accountService.SelectedAccount;
            if (account == null || _avatarService == null)
            {
                return;
            }

            try
            {
                _avatarService.ResetCustomAvatar(account);
                NotifyAvatar(L.AccountsUi.AvatarReset);
            }
            catch (Exception)
            {
                NotifyAvatar(L.AccountsUi.AvatarUpdateFailed);
            }
        }

        private async Task LoadAccountAvatarAsync(bool forceRefresh = false)
        {
            int sequence = ++_avatarLoadSequence;
            IAccount account = _accountService == null ? null : _accountService.SelectedAccount;
            if (account == null)
            {
                AccountAvatar = null;
                return;
            }

            try
            {
                byte[] avatar = await AccountAvatarLoader.LoadAsync(_avatarService, _imageDecoder, account, forceRefresh).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    if (sequence == _avatarLoadSequence)
                    {
                        AccountAvatar = avatar;
                    }
                });
            }
            catch (Exception)
            {
            }
        }

        private void NotifyAvatar(string message)
        {
            var handler = ToastRequested;
            if (handler != null)
            {
                handler(message);
            }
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

        private void SetTheme(string mode)
        {
            if (_themeMode == mode || !ThemeTokens.SetTheme(mode))
            {
                return;
            }

            _themeMode = mode;
            RaisePropertyChanged("ThemeMode");
            RaisePropertyChanged("IsLightTheme");
            RaisePropertyChanged("IsDarkTheme");
            _settings.Set("ui.theme", mode);
        }

        public void ToggleTheme()
        {
            SetTheme(IsLightTheme ? ThemeTokens.ThemeDarkValue : ThemeTokens.ThemeLightValue);
        }

        private void ResetAppearance()
        {
            SetTheme(ThemeTokens.ThemeLightValue);
            SetMotion(MotionFullValue);
            GlowEnabled = false;
            BlurEnabled = false;
            Accent = ToHex(ThemeTokens.AccentMoonlight);
            if (ToastRequested != null)
            {
                ToastRequested(L.SettingsUi.AppearanceResetDone);
            }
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
                "ModSourceHint", "SpeedLimitHint", "ProxyHint", "AccountTitle", "AccountManage", "AccountLead", "ChangeAvatarLabel", "ResetAvatarLabel", "RefreshAvatarLabel", "AccountTypeLabel",
                "AppearanceLead", "ThemeLabel", "ThemeLight", "ThemeDark", "MotionLabel", "MotionHint", "MotionFull", "MotionReduced", "GlowLabel",
                "GlowHint", "BlurLabel", "BlurHint", "AppearanceReset", "UpdateStatusLabel",
                "UpdateAutoCheckHint", "JavaLead", "JavaGlobalHint", "JavaBits64", "JavaSourceScan",
                "ArgumentsTitle", "ArgumentsLead", "JvmPlaceholder", "GamePlaceholder", "ArgumentsWarning",
                "MirrorsTitle", "MirrorsLead", "MirrorsHint", "MirrorsAdd", "MirrorsBmclapiDesc",
                "MirrorsMcimDesc", "MirrorsCustomTag", "ApiCurseforgeKeyPlaceholder",
                "ApiCurseforgeKeyHint", "ApiPrivacyNote"
            };
            for (int i = 0; i < names.Length; i++)
            {
                RaisePropertyChanged(names[i]);
            }
        }
    }
}
