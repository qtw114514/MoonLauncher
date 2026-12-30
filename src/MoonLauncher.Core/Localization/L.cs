using System;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Localization
{
    public static partial class L
    {
        public const string FallbackCulture = "zh-CN";

        private static readonly Localizer Localizer = new Localizer();
        private static string _culture = FallbackCulture;

        public static event Action Changed;

        public static string Culture
        {
            get { return _culture; }
        }

        public static void UseCulture(string culture)
        {
            if (string.IsNullOrEmpty(culture))
            {
                culture = FallbackCulture;
            }

            if (culture == _culture)
            {
                return;
            }

            _culture = culture;
            try
            {
                System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
            }
            catch (System.Globalization.CultureNotFoundException)
            {
            }
            var handler = Changed;
            if (handler != null)
            {
                handler();
            }
        }

        public static class App
        {
            public static string Title
            {
                get { return Localizer.Get(_culture, "app.title"); }
            }

            public static string StatusReady
            {
                get { return Localizer.Get(_culture, "app.status.ready"); }
            }
        }
    }
}
