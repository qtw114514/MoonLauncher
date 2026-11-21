namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public static class Settings
        {
            public static string CorruptReset
            {
                get { return Localizer.Get(_culture, "settings.corruptReset"); }
            }

            public static string SaveFailed
            {
                get { return Localizer.Get(_culture, "settings.saveFailed"); }
            }
        }
    }
}
