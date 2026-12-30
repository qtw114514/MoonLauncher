using System;
using System.Collections.Generic;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        public const string CommonMode = "common";
        public const string AdvancedMode = "advanced";

        private string _selectedMode = CommonMode;
        private string _selectedSection = "sec-launch";

        public RelayCommand ShowCommonModeCommand { get; private set; }

        public RelayCommand ShowAdvancedModeCommand { get; private set; }

        public RelayCommand SelectSectionCommand { get; private set; }

        public string SelectedMode
        {
            get { return _selectedMode; }
            set { SelectMode(value); }
        }

        public bool IsCommonMode
        {
            get { return SelectedMode == CommonMode; }
        }

        public bool IsAdvancedMode
        {
            get { return SelectedMode == AdvancedMode; }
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
                RaisePropertyChanged("IsLaunchSection");
                RaisePropertyChanged("IsDownloadSection");
                RaisePropertyChanged("IsAccountSection");
                RaisePropertyChanged("IsAppearanceSection");
                RaisePropertyChanged("IsUpdateSection");
                RaisePropertyChanged("IsJavaSection");
                RaisePropertyChanged("IsArgumentsSection");
                RaisePropertyChanged("IsMirrorsSection");
                RaisePropertyChanged("IsWidgetsSection");
                RaisePropertyChanged("IsXboxSection");
            }
        }

        public bool IsWidgetsSection { get { return string.Equals(SelectedSection, "sec-widgets", StringComparison.Ordinal); } }
        public bool IsXboxSection { get { return string.Equals(SelectedSection, "sec-xbox", StringComparison.Ordinal); } }
        public string XboxSectionLabel { get { return L.MultiplayerUi.MultiplayerSettings; } }

        public string SettingsTitle { get { return L.SettingsUi.Title; } }
        public string SettingsSubtitle { get { return L.SettingsUi.Subtitle; } }
        public string CommonModeLabel { get { return L.SettingsUi.CommonMode; } }
        public string AdvancedModeLabel { get { return L.SettingsUi.AdvancedMode; } }
        public string LaunchSectionLabel { get { return L.SettingsUi.LaunchSection; } }
        public string DownloadSectionLabel { get { return L.SettingsUi.DownloadSection; } }
        public string AccountSectionLabel { get { return L.SettingsUi.AccountSection; } }
        public string AppearanceSectionLabel { get { return L.SettingsUi.AppearanceSection; } }
        public string UpdateSectionLabel { get { return L.SettingsUi.UpdateSection; } }
        public string JavaSectionLabel { get { return L.SettingsUi.JavaSection; } }
        public string ArgumentsSectionLabel { get { return L.SettingsUi.ArgumentsSection; } }
        public string MirrorsSectionLabel { get { return L.SettingsUi.MirrorsSection; } }
        public string UpdateAdvancedSectionLabel { get { return L.SettingsUi.UpdateAdvancedSection; } }
        public string WidgetsSectionLabel { get { return L.Widgets.Title; } }

        public void SelectMode(string mode)
        {
            string normalized = string.Equals(mode, AdvancedMode, StringComparison.OrdinalIgnoreCase)
                ? AdvancedMode
                : CommonMode;
            string section = normalized == AdvancedMode ? "sec-java" : "sec-launch";
            SetMode(normalized);
            SelectedSection = section;
        }

        public void SelectSection(string section)
        {
            string normalized = NormalizeSection(section);
            if (normalized == null)
            {
                return;
            }

            SetMode(IsAdvancedSection(normalized) ? AdvancedMode : CommonMode);
            SelectedSection = normalized;
        }

        private void InitializeSections()
        {
            ShowCommonModeCommand = new RelayCommand(() => SelectMode(CommonMode), null);
            ShowAdvancedModeCommand = new RelayCommand(() => SelectMode(AdvancedMode), null);
            SelectSectionCommand = new RelayCommand(parameter => SelectSection(parameter as string), null);
        }

        private void SetMode(string mode)
        {
            if (_selectedMode == mode)
            {
                return;
            }

            _selectedMode = mode;
            RaisePropertyChanged("SelectedMode");
            RaisePropertyChanged("IsCommonMode");
            RaisePropertyChanged("IsAdvancedMode");
            RaisePropertyChanged("HeadTitle");
            RaisePropertyChanged("HeadSubtitle");
        }

        private static string NormalizeSection(string section)
        {
            switch ((section ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "launch":
                case "sec-launch":
                    return "sec-launch";
                case "download":
                case "sec-download":
                    return "sec-download";
                case "account":
                case "sec-account":
                    return "sec-account";
                case "ui":
                case "appearance":
                case "sec-ui":
                    return "sec-ui";
                case "update":
                case "sec-update":
                    return "sec-update";
                case "widgets":
                case "sec-widgets":
                    return "sec-widgets";
                case "xbox":
                case "multiplayer":
                case "sec-xbox":
                    return "sec-xbox";
                case "java":
                case "sec-java":
                    return "sec-java";
                case "args":
                case "arguments":
                case "sec-args":
                    return "sec-args";
                case "mirrors":
                case "sec-mirrors":
                    return "sec-mirrors";
                case "update-advanced":
                case "sec-update-advanced":
                    return "sec-update-advanced";
                default:
                    return null;
            }
        }

        private static bool IsAdvancedSection(string section)
        {
            return section == "sec-java" || section == "sec-args" || section == "sec-mirrors"
                || section == "sec-update-advanced";
        }

        private void RefreshSectionLabels()
        {
            RaisePropertyChanged("SettingsTitle");
            RaisePropertyChanged("SettingsSubtitle");
            RaisePropertyChanged("CommonModeLabel");
            RaisePropertyChanged("AdvancedModeLabel");
            RaisePropertyChanged("LaunchSectionLabel");
            RaisePropertyChanged("DownloadSectionLabel");
            RaisePropertyChanged("AccountSectionLabel");
            RaisePropertyChanged("AppearanceSectionLabel");
            RaisePropertyChanged("UpdateSectionLabel");
            RaisePropertyChanged("JavaSectionLabel");
            RaisePropertyChanged("ArgumentsSectionLabel");
            RaisePropertyChanged("MirrorsSectionLabel");
            RaisePropertyChanged("UpdateAdvancedSectionLabel");
            RaisePropertyChanged("WidgetsSectionLabel");
            RaisePropertyChanged("XboxSectionLabel");
        }
    }
}
