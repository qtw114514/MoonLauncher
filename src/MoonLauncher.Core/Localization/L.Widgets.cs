namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class Widgets
        {
            public static string ClockTitle
            {
                get { return Localizer.Get(_culture, "widgets.clock.title"); }
            }

            public static string LatestTitle
            {
                get { return Localizer.Get(_culture, "widgets.latest.title"); }
            }

            public static string LatestInstall
            {
                get { return Localizer.Get(_culture, "widgets.latest.install"); }
            }

            public static string LatestInstalling
            {
                get { return Localizer.Get(_culture, "widgets.latest.installing"); }
            }

            public static string LatestUnavailable
            {
                get { return Localizer.Get(_culture, "widgets.latest.unavailable"); }
            }

            public static string LatestLoadFailed
            {
                get { return Localizer.Get(_culture, "widgets.latest.loadFailed"); }
            }

            public static string LatestInstallDone
            {
                get { return Localizer.Get(_culture, "widgets.latest.installDone"); }
            }

            public static string LatestInstallFailed
            {
                get { return Localizer.Get(_culture, "widgets.latest.installFailed"); }
            }

            public static string CountdownTitle
            {
                get { return Localizer.Get(_culture, "widgets.countdown.title"); }
            }

            public static string CountdownInvalidDate
            {
                get { return Localizer.Get(_culture, "widgets.countdown.invalidDate"); }
            }

            public static string CountdownToday
            {
                get { return Localizer.Get(_culture, "widgets.countdown.today"); }
            }

            public static string CountdownRemainingFormat
            {
                get { return Localizer.Get(_culture, "widgets.countdown.remainingFormat"); }
            }

            public static string CountdownElapsedFormat
            {
                get { return Localizer.Get(_culture, "widgets.countdown.elapsedFormat"); }
            }

            public static string PlaytimeTitle
            {
                get { return Localizer.Get(_culture, "widgets.playtime.title"); }
            }

            public static string PlaytimeNoVersion
            {
                get { return Localizer.Get(_culture, "widgets.playtime.noVersion"); }
            }

            public static string PlaytimeUnavailable
            {
                get { return Localizer.Get(_culture, "widgets.playtime.unavailable"); }
            }
        }
    }
}
