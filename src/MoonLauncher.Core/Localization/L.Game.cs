namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class Game
        {
            public static string StageManifest
            {
                get { return Localizer.Get(_culture, "game.install.stageManifest"); }
            }

            public static string StageVersionJson
            {
                get { return Localizer.Get(_culture, "game.install.stageVersionJson"); }
            }

            public static string StageClient
            {
                get { return Localizer.Get(_culture, "game.install.stageClient"); }
            }

            public static string StageLibraries
            {
                get { return Localizer.Get(_culture, "game.install.stageLibraries"); }
            }

            public static string StageNatives
            {
                get { return Localizer.Get(_culture, "game.install.stageNatives"); }
            }

            public static string StageAssetIndex
            {
                get { return Localizer.Get(_culture, "game.install.stageAssetIndex"); }
            }

            public static string StageAssets
            {
                get { return Localizer.Get(_culture, "game.install.stageAssets"); }
            }

            public static string StageWaitingNetwork
            {
                get { return Localizer.Get(_culture, "game.install.stageWaitingNetwork"); }
            }

            public static string VersionNotFound
            {
                get { return Localizer.Get(_culture, "game.install.versionNotFound"); }
            }

            public static string VersionJsonMissing
            {
                get { return Localizer.Get(_culture, "game.install.versionJsonMissing"); }
            }

            public static string ParentVersionMissing
            {
                get { return Localizer.Get(_culture, "game.install.parentVersionMissing"); }
            }

            public static string InheritanceCycle
            {
                get { return Localizer.Get(_culture, "game.install.inheritanceCycle"); }
            }

            public static string LoaderTargetMatchesVanilla
            {
                get { return Localizer.Get(_culture, "game.install.loaderTargetMatchesVanilla"); }
            }

            public static string VersionAlreadyExists
            {
                get { return Localizer.Get(_culture, "game.install.versionAlreadyExists"); }
            }

            public static string ChecksumMismatch
            {
                get { return Localizer.Get(_culture, "game.install.checksumMismatch"); }
            }

            public static string NoDownloadSource
            {
                get { return Localizer.Get(_culture, "game.install.noDownloadSource"); }
            }

            public static string NativesFailed
            {
                get { return Localizer.Get(_culture, "game.install.nativesFailed"); }
            }

            public static string VersionManifestInvalid
            {
                get { return Localizer.Get(_culture, "game.versionManifestInvalid"); }
            }

            public static string JavaStageIndex
            {
                get { return Localizer.Get(_culture, "game.java.stageIndex"); }
            }

            public static string JavaStageDownload
            {
                get { return Localizer.Get(_culture, "game.java.stageDownload"); }
            }

            public static string JavaNotFound
            {
                get { return Localizer.Get(_culture, "game.java.notFound"); }
            }

            public static string JavaPathInvalid
            {
                get { return Localizer.Get(_culture, "game.java.pathInvalid"); }
            }

            public static string JavaVersionIncompatible
            {
                get { return Localizer.Get(_culture, "game.java.versionIncompatible"); }
            }

            public static string JavaVersionTooNew
            {
                get { return Localizer.Get(_culture, "game.java.versionTooNew"); }
            }

            public static string JavaInstallInvalid
            {
                get { return Localizer.Get(_culture, "game.java.installInvalid"); }
            }

            public static string ProcessorFailed
            {
                get { return Localizer.Get(_culture, "game.loader.processorFailed"); }
            }

            public static string ProcessorOutputInvalid
            {
                get { return Localizer.Get(_culture, "game.loader.processorOutputInvalid"); }
            }
        }
    }
}
