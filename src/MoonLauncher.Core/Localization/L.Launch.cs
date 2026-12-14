namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class Launch
        {
            public static string StartFailed
            {
                get { return Localizer.Get(_culture, "game.launch.startFailed"); }
            }

            public static string StartFailedDetail
            {
                get { return Localizer.Get(_culture, "game.launch.startFailedDetail"); }
            }

            public static string AlreadyRunning
            {
                get { return Localizer.Get(_culture, "game.launch.alreadyRunning"); }
            }

            public static string InstanceRunning
            {
                get { return Localizer.Get(_culture, "game.launch.instanceRunning"); }
            }

            public static string AbnormalExit
            {
                get { return Localizer.Get(_culture, "game.launch.abnormalExit"); }
            }

            public static string ScriptTokenWarning
            {
                get { return Localizer.Get(_culture, "game.launch.scriptTokenWarning"); }
            }
        }

        public static class Loaders
        {
            public static string StageInstaller
            {
                get { return Localizer.Get(_culture, "game.loaders.stageInstaller"); }
            }

            public static string ListFailed
            {
                get { return Localizer.Get(_culture, "game.loaders.listFailed"); }
            }

            public static string NoVersionForMc
            {
                get { return Localizer.Get(_culture, "game.loaders.noVersionForMc"); }
            }

            public static string VersionNotFound
            {
                get { return Localizer.Get(_culture, "game.loaders.versionNotFound"); }
            }

            public static string ProfileMissing
            {
                get { return Localizer.Get(_culture, "game.loaders.profileMissing"); }
            }

            public static string InstallerChecksumUnavailable
            {
                get { return Localizer.Get(_culture, "game.loaders.installerChecksumUnavailable"); }
            }

            public static string InstallerChecksumMismatch
            {
                get { return Localizer.Get(_culture, "game.loaders.installerChecksumMismatch"); }
            }

            public static string DownloadsPageChanged
            {
                get { return Localizer.Get(_culture, "game.loaders.downloadsPageChanged"); }
            }

            public static string NotSupported
            {
                get { return Localizer.Get(_culture, "game.loaders.notSupported"); }
            }

            public static string StageFabricApi
            {
                get { return Localizer.Get(_culture, "game.loaders.stageFabricApi"); }
            }

            public static string FabricApiNoMatch
            {
                get { return Localizer.Get(_culture, "game.loaders.fabricApiNoMatch"); }
            }

            public static string FabricApiFailed
            {
                get { return Localizer.Get(_culture, "game.loaders.fabricApiFailed"); }
            }

            public static string OptiFineRequiresModLoader
            {
                get { return Localizer.Get(_culture, "game.loaders.optiFineRequiresModLoader"); }
            }

            public static string LiteLoaderUnsupportedMc
            {
                get { return Localizer.Get(_culture, "game.loaders.liteLoaderUnsupportedMc"); }
            }

            public static string ModDependencyNoMatch
            {
                get { return Localizer.Get(_culture, "game.loaders.modDependencyNoMatch"); }
            }
        }
    }
}
