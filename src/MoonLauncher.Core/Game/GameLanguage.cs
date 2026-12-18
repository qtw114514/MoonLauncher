using System;
using System.Globalization;
using System.IO;
using System.Text;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Game
{
    internal static class GameLanguage
    {
        internal static Func<CultureInfo> SystemCultureOverride { get; set; }

        public static void EnsureSystemLanguage(string gameDir, DateTime versionReleaseTime)
        {
            if (string.IsNullOrEmpty(gameDir))
            {
                return;
            }

            try
            {
                string path = Path.Combine(gameDir, "options.txt");
                string[] lines = File.Exists(path) ? File.ReadAllLines(path) : new string[0];
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith("lang:", StringComparison.Ordinal))
                    {
                        return;
                    }
                }

                CultureInfo culture = SystemCultureOverride != null
                    ? SystemCultureOverride()
                    : CultureInfo.InstalledUICulture;
                bool legacy = versionReleaseTime != DateTime.MinValue
                    && versionReleaseTime < new DateTime(2018, 7, 1);
                string locale = MapToMinecraftLocale(culture, legacy);
                Directory.CreateDirectory(gameDir);
                string content = lines.Length == 0
                    ? "lang:" + locale + "\n"
                    : string.Join("\n", lines).TrimEnd('\r', '\n') + "\nlang:" + locale + "\n";
                File.WriteAllText(path, content, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log.Warn("apply system game language failed: " + ex.Message);
            }
        }

        internal static string MapToMinecraftLocale(CultureInfo culture, bool legacy)
        {
            if (culture == null || string.IsNullOrEmpty(culture.Name))
            {
                return legacy ? "en_US" : "en_us";
            }

            string name = culture.Name;
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                bool hongKong = name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase);
                bool traditional = hongKong
                    || name.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase);
                if (hongKong && !legacy)
                {
                    return "zh_hk";
                }

                if (legacy)
                {
                    return traditional ? "zh_TW" : "zh_CN";
                }

                return traditional ? "zh_tw" : "zh_cn";
            }

            int dash = name.IndexOf('-');
            if (legacy && dash > 0)
            {
                return name.Substring(0, dash).ToLowerInvariant() + "_" + name.Substring(dash + 1).ToUpperInvariant();
            }

            return name.ToLowerInvariant().Replace('-', '_');
        }
    }
}
