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
            public static string SaveHint { get { return Localizer.Get(_culture, "settings.ui.save.hint"); } }
            public static string SaveDone { get { return Localizer.Get(_culture, "settings.ui.save.done"); } }
            public static string CommonTitle { get { return Localizer.Get(_culture, "settings.ui.commonTitle"); } }
            public static string CommonSubtitle { get { return Localizer.Get(_culture, "settings.ui.commonSubtitle"); } }
            public static string AdvancedTitle { get { return Localizer.Get(_culture, "settings.ui.advancedTitle"); } }
            public static string AdvancedSubtitle { get { return Localizer.Get(_culture, "settings.ui.advancedSubtitle"); } }
            public static string BackToMore { get { return Localizer.Get(_culture, "settings.ui.backToMore"); } }
            public static string BasicLaunchTitle { get { return Localizer.Get(_culture, "settings.ui.launch.basicTitle"); } }
            public static string IsolationHint { get { return Localizer.Get(_culture, "settings.ui.launch.isolationHint"); } }
            public static string AfterLaunchHint { get { return Localizer.Get(_culture, "settings.ui.launch.afterLaunchHint"); } }
            public static string AutoMemoryHint { get { return Localizer.Get(_culture, "settings.ui.launch.autoMemoryHint"); } }
            public static string WindowSizeLabel { get { return Localizer.Get(_culture, "settings.ui.launch.windowSize"); } }
            public static string WindowSizeHint { get { return Localizer.Get(_culture, "settings.ui.launch.windowSizeHint"); } }
            public static string WindowTitleHint { get { return Localizer.Get(_culture, "settings.ui.launch.windowTitleHint"); } }
            public static string WindowTitleNote { get { return Localizer.Get(_culture, "settings.ui.launch.windowTitleNote"); } }
            public static string GameSourceHint { get { return Localizer.Get(_culture, "settings.ui.download.gameSourceHint"); } }
            public static string ModSourceHint { get { return Localizer.Get(_culture, "settings.ui.download.modSourceHint"); } }
            public static string SpeedLimitHint { get { return Localizer.Get(_culture, "settings.ui.download.speedLimitHint"); } }
            public static string AccountNone { get { return Localizer.Get(_culture, "settings.ui.account.none"); } }
            public static string AccountTitle { get { return Localizer.Get(_culture, "settings.ui.account.title"); } }
            public static string AccountManage { get { return Localizer.Get(_culture, "settings.ui.account.manage"); } }
            public static string AccountLead { get { return Localizer.Get(_culture, "settings.ui.account.lead"); } }
            public static string AppearanceLead { get { return Localizer.Get(_culture, "settings.ui.appearance.lead"); } }
            public static string MotionLabel { get { return Localizer.Get(_culture, "settings.ui.appearance.motion"); } }
            public static string MotionHint { get { return Localizer.Get(_culture, "settings.ui.appearance.motionHint"); } }
            public static string MotionFull { get { return Localizer.Get(_culture, "settings.ui.appearance.motionFull"); } }
            public static string MotionReduced { get { return Localizer.Get(_culture, "settings.ui.appearance.motionReduced"); } }
            public static string GlowLabel { get { return Localizer.Get(_culture, "settings.ui.appearance.glow"); } }
            public static string GlowHint { get { return Localizer.Get(_culture, "settings.ui.appearance.glowHint"); } }
            public static string BlurLabel { get { return Localizer.Get(_culture, "settings.ui.appearance.blur"); } }
            public static string BlurHint { get { return Localizer.Get(_culture, "settings.ui.appearance.blurHint"); } }
            public static string AppearanceReset { get { return Localizer.Get(_culture, "settings.ui.appearance.reset"); } }
            public static string AppearanceResetDone { get { return Localizer.Get(_culture, "settings.ui.appearance.resetDone"); } }
            public static string UpdateStatusLabel { get { return Localizer.Get(_culture, "settings.ui.update.statusLabel"); } }
            public static string UpdateNotChecked { get { return Localizer.Get(_culture, "settings.ui.update.notChecked"); } }
            public static string UpdateAutoCheckHint { get { return Localizer.Get(_culture, "settings.ui.update.autoCheckHint"); } }
            public static string JavaLead { get { return Localizer.Get(_culture, "settings.ui.java.lead"); } }
            public static string JavaGlobalHint { get { return Localizer.Get(_culture, "settings.ui.java.globalHint"); } }
            public static string JavaBits64 { get { return Localizer.Get(_culture, "settings.ui.java.bits64"); } }
            public static string JavaSourceScan { get { return Localizer.Get(_culture, "settings.ui.java.sourceScan"); } }
            public static string JavaAddManually { get { return Localizer.Get(_culture, "settings.ui.java.addManually"); } }
            public static string JavaScanning { get { return Localizer.Get(_culture, "settings.ui.java.scanning"); } }
            public static string JavaScanDoneFormat { get { return Localizer.Get(_culture, "settings.ui.java.scanDoneFormat"); } }
            public static string JavaRestoreDone { get { return Localizer.Get(_culture, "settings.ui.java.restoreDone"); } }
            public static string JavaDownloadAdded { get { return Localizer.Get(_culture, "settings.ui.java.downloadAdded"); } }
            public static string ArgumentsTitle { get { return Localizer.Get(_culture, "settings.ui.arguments.title"); } }
            public static string ArgumentsLead { get { return Localizer.Get(_culture, "settings.ui.arguments.lead"); } }
            public static string JvmPlaceholder { get { return Localizer.Get(_culture, "settings.ui.arguments.jvmPlaceholder"); } }
            public static string GamePlaceholder { get { return Localizer.Get(_culture, "settings.ui.arguments.gamePlaceholder"); } }
            public static string ArgumentsWarning { get { return Localizer.Get(_culture, "settings.ui.arguments.warning"); } }
            public static string ArgumentsResetDone { get { return Localizer.Get(_culture, "settings.ui.arguments.resetDone"); } }
            public static string MirrorsTitle { get { return Localizer.Get(_culture, "settings.ui.mirrors.title"); } }
            public static string MirrorsLead { get { return Localizer.Get(_culture, "settings.ui.mirrors.lead"); } }
            public static string MirrorsHint { get { return Localizer.Get(_culture, "settings.ui.mirrors.hint"); } }
            public static string MirrorsAdd { get { return Localizer.Get(_culture, "settings.ui.mirrors.add"); } }
            public static string MirrorsBmclapiDesc { get { return Localizer.Get(_culture, "settings.ui.mirrors.bmclapiDesc"); } }
            public static string MirrorsMcimDesc { get { return Localizer.Get(_culture, "settings.ui.mirrors.mcimDesc"); } }
            public static string MirrorsAddTitle { get { return Localizer.Get(_culture, "settings.ui.mirrors.addTitle"); } }
            public static string MirrorsName { get { return Localizer.Get(_culture, "settings.ui.mirrors.name"); } }
            public static string MirrorsNamePlaceholder { get { return Localizer.Get(_culture, "settings.ui.mirrors.namePlaceholder"); } }
            public static string MirrorsUrl { get { return Localizer.Get(_culture, "settings.ui.mirrors.url"); } }
            public static string MirrorsUrlPlaceholder { get { return Localizer.Get(_culture, "settings.ui.mirrors.urlPlaceholder"); } }
            public static string MirrorsAddNote { get { return Localizer.Get(_culture, "settings.ui.mirrors.addNote"); } }
            public static string MirrorsUrlInvalid { get { return Localizer.Get(_culture, "settings.ui.mirrors.urlInvalid"); } }
            public static string MirrorsAddedFormat { get { return Localizer.Get(_culture, "settings.ui.mirrors.addedFormat"); } }
            public static string MirrorsDefaultName { get { return Localizer.Get(_culture, "settings.ui.mirrors.defaultName"); } }
            public static string MirrorsCustomTag { get { return Localizer.Get(_culture, "settings.ui.mirrors.customTag"); } }
            public static string ApiClientIdPlaceholder { get { return Localizer.Get(_culture, "settings.ui.api.clientIdPlaceholder"); } }
            public static string ApiClientIdHint { get { return Localizer.Get(_culture, "settings.ui.api.clientIdHint"); } }
            public static string ApiCurseforgeKeyPlaceholder { get { return Localizer.Get(_culture, "settings.ui.api.curseforgeKeyPlaceholder"); } }
            public static string ApiCurseforgeKeyHint { get { return Localizer.Get(_culture, "settings.ui.api.curseforgeKeyHint"); } }
            public static string ApiPrivacyNote { get { return Localizer.Get(_culture, "settings.ui.api.privacyNote"); } }
        }
    }
}
