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

            public static string DownloadsPageChanged
            {
                get { return Localizer.Get(_culture, "game.loaders.downloadsPageChanged"); }
            }

            public static string NotSupported
            {
                get { return Localizer.Get(_culture, "game.loaders.notSupported"); }
            }
        }
    }
}
