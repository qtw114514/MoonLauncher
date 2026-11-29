using System.Collections.Generic;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private void InitializeExtendedSettings()
        {
            InitializeSections();
            InitializeLaunchSettings();
            InitializeDownloadSettings();
            InitializeAppearanceSettings();
            InitializeUpdateSettings();
            InitializeAdvancedSettings();
        }

        private void RefreshExtendedLocalized()
        {
            RefreshSectionLabels();
            RefreshLaunchLabels();
            RefreshDownloadLabels();
            RefreshAppearanceLabels();
            RefreshUpdateLabels();
            RefreshAdvancedLabels();
            RefreshUiLabels();
        }

        private static void RefreshOptionLabels(IList<SettingOption> options)
        {
            foreach (SettingOption option in options)
            {
                option.RefreshLabel();
            }
        }
    }
}
