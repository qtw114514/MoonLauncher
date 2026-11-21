namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class SettingsUi
        {
            public static string Title { get { return Localizer.Get(_culture, "settings.ui.title"); } }
            public static string Subtitle { get { return Localizer.Get(_culture, "settings.ui.subtitle"); } }
            public static string CommonMode { get { return Localizer.Get(_culture, "settings.ui.mode.common"); } }
            public static string AdvancedMode { get { return Localizer.Get(_culture, "settings.ui.mode.advanced"); } }
            public static string LaunchSection { get { return Localizer.Get(_culture, "settings.ui.section.launch"); } }
            public static string DownloadSection { get { return Localizer.Get(_culture, "settings.ui.section.download"); } }
            public static string AccountSection { get { return Localizer.Get(_culture, "settings.ui.section.account"); } }
            public static string AppearanceSection { get { return Localizer.Get(_culture, "settings.ui.section.appearance"); } }
            public static string UpdateSection { get { return Localizer.Get(_culture, "settings.ui.section.update"); } }
            public static string JavaSection { get { return Localizer.Get(_culture, "settings.ui.section.java"); } }
            public static string ArgumentsSection { get { return Localizer.Get(_culture, "settings.ui.section.arguments"); } }
            public static string MirrorsSection { get { return Localizer.Get(_culture, "settings.ui.section.mirrors"); } }
            public static string ApiSection { get { return Localizer.Get(_culture, "settings.ui.section.api"); } }
            public static string UpdateAdvancedSection { get { return Localizer.Get(_culture, "settings.ui.section.updateAdvanced"); } }
            public static string Components { get { return Localizer.Get(_culture, "settings.ui.components"); } }

            public static string AfterLaunch { get { return Localizer.Get(_culture, "settings.ui.launch.afterLaunch"); } }
            public static string AfterLaunchMinimize { get { return Localizer.Get(_culture, "settings.ui.launch.afterLaunchOption.minimize"); } }
            public static string AfterLaunchHide { get { return Localizer.Get(_culture, "settings.ui.launch.afterLaunchOption.hide"); } }
            public static string AfterLaunchNone { get { return Localizer.Get(_culture, "settings.ui.launch.afterLaunchOption.none"); } }
            public static string AfterLaunchClose { get { return Localizer.Get(_culture, "settings.ui.launch.afterLaunchOption.close"); } }
            public static string AutoMemory { get { return Localizer.Get(_culture, "settings.ui.launch.autoMemory"); } }
            public static string WindowTitle { get { return Localizer.Get(_culture, "settings.ui.launch.windowTitle"); } }

            public static string GameSource { get { return Localizer.Get(_culture, "settings.ui.download.gameSource"); } }
            public static string ModSource { get { return Localizer.Get(_culture, "settings.ui.download.modSource"); } }
            public static string SpeedLimit { get { return Localizer.Get(_culture, "settings.ui.download.speedLimit"); } }
            public static string SourceMirrorFirst { get { return Localizer.Get(_culture, "settings.ui.download.source.mirrorFirst"); } }
            public static string SourceOfficialFirst { get { return Localizer.Get(_culture, "settings.ui.download.source.officialFirst"); } }
            public static string SourceOfficialOnly { get { return Localizer.Get(_culture, "settings.ui.download.source.officialOnly"); } }

            public static string ThemeColor { get { return Localizer.Get(_culture, "settings.ui.appearance.themeColor"); } }
            public static string CustomAccent { get { return Localizer.Get(_culture, "settings.ui.appearance.customAccent"); } }
            public static string BackgroundImage { get { return Localizer.Get(_culture, "settings.ui.appearance.backgroundImage"); } }
            public static string PickBackground { get { return Localizer.Get(_culture, "settings.ui.appearance.pickBackground"); } }
            public static string ClearBackground { get { return Localizer.Get(_culture, "settings.ui.appearance.clearBackground"); } }
            public static string HomeUrl { get { return Localizer.Get(_culture, "settings.ui.appearance.homeUrl"); } }
            public static string ImageFileFilter { get { return Localizer.Get(_culture, "settings.ui.appearance.imageFileFilter"); } }
            public static string AccentMoonlight { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.moonlight"); } }
            public static string AccentGrass { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.grass"); } }
            public static string AccentEnder { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.ender"); } }
            public static string AccentLava { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.lava"); } }
            public static string AccentSakura { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.sakura"); } }
            public static string AccentPrismarine { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.prismarine"); } }
            public static string AccentRedstone { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.redstone"); } }
            public static string AccentObsidian { get { return Localizer.Get(_culture, "settings.ui.appearance.accent.obsidian"); } }

            public static string AutoCheckUpdates { get { return Localizer.Get(_culture, "settings.ui.update.autoCheck"); } }
            public static string CheckUpdate { get { return Localizer.Get(_culture, "settings.ui.update.check"); } }
            public static string CheckingUpdates { get { return Localizer.Get(_culture, "settings.ui.update.checking"); } }
            public static string UpdateAvailableFormat { get { return Localizer.Get(_culture, "settings.ui.update.availableFormat"); } }
            public static string NoUpdateAvailable { get { return Localizer.Get(_culture, "settings.ui.update.noUpdate"); } }
            public static string UpdateCheckFailed { get { return Localizer.Get(_culture, "settings.ui.update.failed"); } }
            public static string CurrentVersionFormat { get { return Localizer.Get(_culture, "settings.ui.update.currentVersionFormat"); } }

            public static string RestoreAutomaticJava { get { return Localizer.Get(_culture, "settings.ui.java.restoreAutomatic"); } }
            public static string ScanJava { get { return Localizer.Get(_culture, "settings.ui.java.scan"); } }
            public static string AddJava { get { return Localizer.Get(_culture, "settings.ui.java.add"); } }
            public static string DownloadJava { get { return Localizer.Get(_culture, "settings.ui.java.download"); } }
            public static string GlobalJava { get { return Localizer.Get(_culture, "settings.ui.java.global"); } }
            public static string AutomaticJava { get { return Localizer.Get(_culture, "settings.ui.java.automatic"); } }
            public static string JavaFileFilter { get { return Localizer.Get(_culture, "settings.ui.java.fileFilter"); } }

            public static string JvmArguments { get { return Localizer.Get(_culture, "settings.ui.arguments.jvm"); } }
            public static string GameArguments { get { return Localizer.Get(_culture, "settings.ui.arguments.game"); } }
            public static string ResetArguments { get { return Localizer.Get(_culture, "settings.ui.arguments.reset"); } }
            public static string Bmclapi { get { return Localizer.Get(_culture, "settings.ui.mirrors.bmclapi"); } }
            public static string Mcim { get { return Localizer.Get(_culture, "settings.ui.mirrors.mcim"); } }
            public static string UpdateSources { get { return Localizer.Get(_culture, "settings.ui.updateAdvanced.sources"); } }
            public static string OperationFailed { get { return Localizer.Get(_culture, "settings.ui.operationFailed"); } }
        }
    }
}
