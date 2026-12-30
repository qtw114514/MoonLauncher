namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class Content
        {
            public static class Search
            {
                public static string NoResults
                {
                    get { return Localizer.Get(_culture, "content.search.noResults"); }
                }
            }

            public static string SourceDisabled
            {
                get { return Localizer.Get(_culture, "content.sourceDisabled"); }
            }

            public static class CurseForge
            {
                public static string KeyMissing
                {
                    get { return Localizer.Get(_culture, "content.curseforge.keyMissing"); }
                }
            }

            public static class Pack
            {
                public static string Invalid
                {
                    get { return Localizer.Get(_culture, "content.pack.invalid"); }
                }

                public static string TargetMissing
                {
                    get { return Localizer.Get(_culture, "content.pack.targetMissing"); }
                }

                public static string GameMissing
                {
                    get { return Localizer.Get(_culture, "content.pack.gameMissing"); }
                }

                public static string McUnknown
                {
                    get { return Localizer.Get(_culture, "content.pack.mcUnknown"); }
                }

                public static string NameConflict
                {
                    get { return Localizer.Get(_culture, "content.pack.nameConflict"); }
                }

                public static string LoaderMissing
                {
                    get { return Localizer.Get(_culture, "content.pack.loaderMissing"); }
                }

                public static string PathUnsafe
                {
                    get { return Localizer.Get(_culture, "content.pack.pathUnsafe"); }
                }

                public static string NoDownloadUrl
                {
                    get { return Localizer.Get(_culture, "content.pack.noDownloadUrl"); }
                }

                public static string StageExtract
                {
                    get { return Localizer.Get(_culture, "content.pack.stageExtract"); }
                }

                public static string StageResolve
                {
                    get { return Localizer.Get(_culture, "content.pack.stageResolve"); }
                }

                public static string StageDownload
                {
                    get { return Localizer.Get(_culture, "content.pack.stageDownload"); }
                }

                public static string UnknownFileCategory
                {
                    get { return Localizer.Get(_culture, "content.pack.unknownFileCategory"); }
                }

                public static string NotEnoughDiskSpace
                {
                    get { return Localizer.Get(_culture, "content.pack.notEnoughDiskSpace"); }
                }
            }

            public static string DownloadFailed
            {
                get { return Localizer.Get(_culture, "content.downloadFailed"); }
            }

            public static class Export
            {
                public static string Done
                {
                    get { return Localizer.Get(_culture, "content.export.done"); }
                }
            }

            public static class Datapack
            {
                public static string Invalid
                {
                    get { return Localizer.Get(_culture, "content.datapack.invalid"); }
                }
            }

            public static class World
            {
                public static string InvalidArchive
                {
                    get { return Localizer.Get(_culture, "content.world.invalidArchive"); }
                }
            }

            public static class Mod
            {
                public static string Duplicate
                {
                    get { return Localizer.Get(_culture, "content.mod.duplicate"); }
                }

                public static string Incompatible
                {
                    get { return Localizer.Get(_culture, "content.mod.incompatible"); }
                }
            }

            public static class Local
            {
                public static string PathOutsideRoot
                {
                    get { return Localizer.Get(_culture, "content.local.pathOutsideRoot"); }
                }

                public static string SymlinkNotSupported
                {
                    get { return Localizer.Get(_culture, "content.local.symlinkNotSupported"); }
                }
            }
        }
    }
}
