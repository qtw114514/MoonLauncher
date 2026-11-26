namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class Http
        {
            public static string AllSourcesFailed
            {
                get { return Localizer.Get(_culture, "http.allSourcesFailed"); }
            }

            public static string Stalled
            {
                get { return Localizer.Get(_culture, "http.stalled"); }
            }

            public static string TooSlow
            {
                get { return Localizer.Get(_culture, "http.tooSlow"); }
            }

            public static string NotAFile
            {
                get { return Localizer.Get(_culture, "http.notAFile"); }
            }
        }
    }
}
