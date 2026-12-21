using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private IList<SettingOption> _accentOptions;
        private string _accent;
        private string _customAccentInput;
        private string _backgroundImagePath;
        private string _homeUrl;
        private bool _operationFailed;

        public IList<SettingOption> AccentOptions
        {
            get { return _accentOptions; }
        }

        public string Accent
        {
            get { return _accent; }
            set
            {
                if (!ThemeTokens.IsValidAccent(value))
                {
                    return;
                }

                string normalized = value.Trim().ToUpperInvariant();
                if (_accent == normalized)
                {
                    return;
                }

                ThemeTokens.SetAccent(normalized);
                _accent = normalized;
                _customAccentInput = normalized;
                SyncAccentSelection();
                RaisePropertyChanged("Accent");
                RaisePropertyChanged("ThemeAccent");
                RaisePropertyChanged("CustomAccentInput");
                _settings.Set("ui.accent", normalized);
            }
        }

        public string CustomAccentInput
        {
            get { return _customAccentInput; }
            set
            {
                string text = value ?? string.Empty;
                if (string.Equals(_customAccentInput, text, StringComparison.Ordinal))
                {
                    return;
                }

                _customAccentInput = text;
                RaisePropertyChanged("CustomAccentInput");
                if (ThemeTokens.IsValidAccent(text))
                {
                    Accent = text;
                }
            }
        }

        public string ThemeAccent
        {
            get { return Accent; }
            set { Accent = value; }
        }

        public string BackgroundImagePath
        {
            get { return _backgroundImagePath; }
            set
            {
                value = value ?? string.Empty;
                if (_backgroundImagePath == value)
                {
                    return;
                }

                _backgroundImagePath = value;
                RaisePropertyChanged("BackgroundImagePath");
                RaisePropertyChanged("HasBackgroundImage");
                _settings.Set("ui.backgroundImage", value);
            }
        }

        public bool HasBackgroundImage
        {
            get { return BackgroundImagePath.Length > 0; }
        }

        public string HomeUrl
        {
            get { return _homeUrl; }
            set
            {
                value = value ?? string.Empty;
                if (_homeUrl == value)
                {
                    return;
                }

                _homeUrl = value;
                RaisePropertyChanged("HomeUrl");
                RaisePropertyChanged("CustomHomeUrl");
                _settings.Set("ui.homeUrl", value);
            }
        }

        public string CustomHomeUrl
        {
            get { return HomeUrl; }
            set { HomeUrl = value; }
        }

        public string OperationStatusText
        {
            get { return _operationFailed ? L.SettingsUi.OperationFailed : string.Empty; }
        }

        public RelayCommand SelectAccentCommand { get; private set; }

        public AsyncRelayCommand PickBackgroundCommand { get; private set; }

        public RelayCommand ClearBackgroundCommand { get; private set; }

        public string ThemeColorLabel { get { return L.SettingsUi.ThemeColor; } }
        public string CustomAccentLabel { get { return L.SettingsUi.CustomAccent; } }
        public string BackgroundImageLabel { get { return L.SettingsUi.BackgroundImage; } }
        public string PickBackgroundText { get { return L.SettingsUi.PickBackground; } }
        public string ClearBackgroundText { get { return L.SettingsUi.ClearBackground; } }
        public string HomeUrlLabel { get { return L.SettingsUi.HomeUrl; } }

        public async Task PickBackgroundAsync()
        {
            if (_filePicker == null)
            {
                return;
            }

            try
            {
                string path = await _filePicker.PickFileAsync(L.SettingsUi.ImageFileFilter).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(path))
                {
                    BackgroundImagePath = path;
                }

                SetOperationFailed(false);
            }
            catch (Exception)
            {
                SetOperationFailed(true);
            }
        }

        private void InitializeAppearanceSettings()
        {
            _accentOptions = new List<SettingOption>
            {
                new SettingOption(ToHex(ThemeTokens.AccentMoonlight), () => L.SettingsUi.AccentMoonlight),
                new SettingOption(ToHex(ThemeTokens.AccentGrass), () => L.SettingsUi.AccentGrass),
                new SettingOption(ToHex(ThemeTokens.AccentEnder), () => L.SettingsUi.AccentEnder),
                new SettingOption(ToHex(ThemeTokens.AccentLava), () => L.SettingsUi.AccentLava),
                new SettingOption(ToHex(ThemeTokens.AccentSakura), () => L.SettingsUi.AccentSakura),
                new SettingOption(ToHex(ThemeTokens.AccentPrismarine), () => L.SettingsUi.AccentPrismarine),
                new SettingOption(ToHex(ThemeTokens.AccentRedstone), () => L.SettingsUi.AccentRedstone),
                new SettingOption(ToHex(ThemeTokens.AccentObsidian), () => L.SettingsUi.AccentObsidian),
            };

            string savedAccent = _settings.GetString("ui.accent", ToHex(ThemeTokens.AccentMoonlight));
            _accent = ThemeTokens.IsValidAccent(savedAccent)
                ? savedAccent.Trim().ToUpperInvariant()
                : ToHex(ThemeTokens.AccentMoonlight);
            _customAccentInput = _accent;
            ThemeTokens.TrySetAccent(_accent);
            SyncAccentSelection();
            _backgroundImagePath = _settings.GetString("ui.backgroundImage", string.Empty);
            _homeUrl = _settings.GetString("ui.homeUrl", string.Empty);

            SelectAccentCommand = new RelayCommand(parameter =>
            {
                string value = parameter as string;
                if (value == null)
                {
                    SettingOption option = parameter as SettingOption;
                    value = option == null ? null : option.Value;
                }

                Accent = value;
            }, null);
            PickBackgroundCommand = new AsyncRelayCommand(PickBackgroundAsync, () => _filePicker != null);
            ClearBackgroundCommand = new RelayCommand(() => BackgroundImagePath = string.Empty, null);
        }

        private static string ToHex(string argb)
        {
            return argb.Length == 9 ? "#" + argb.Substring(3) : argb;
        }

        private void SyncAccentSelection()
        {
            if (_accentOptions == null)
            {
                return;
            }

            for (int i = 0; i < _accentOptions.Count; i++)
            {
                _accentOptions[i].IsSelected = string.Equals(_accentOptions[i].Value, _accent, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void SetOperationFailed(bool failed)
        {
            RunOnUi(() =>
            {
                if (_operationFailed == failed)
                {
                    return;
                }

                _operationFailed = failed;
                RaisePropertyChanged("OperationStatusText");
            });
        }

        private void RefreshAppearanceLabels()
        {
            RaisePropertyChanged("ThemeColorLabel");
            RaisePropertyChanged("CustomAccentLabel");
            RaisePropertyChanged("BackgroundImageLabel");
            RaisePropertyChanged("PickBackgroundText");
            RaisePropertyChanged("ClearBackgroundText");
            RaisePropertyChanged("HomeUrlLabel");
            RaisePropertyChanged("OperationStatusText");
            RefreshOptionLabels(_accentOptions);
        }
    }
}
