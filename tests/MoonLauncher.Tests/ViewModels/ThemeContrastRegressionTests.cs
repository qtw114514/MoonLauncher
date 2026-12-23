using System;
using System.Globalization;
using MoonLauncher.ViewModels.Ui;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class ThemeContrastRegressionTests
    {
        [Theory]
        [InlineData("#F8FAFC")]
        [InlineData("#FFFFFF")]
        [InlineData("#F5E663")]
        public void NearWhiteAccentTextMeetsFourPointFiveContrastOnSurfaces(string accent)
        {
            string beforeTheme = ThemeTokens.CurrentTheme;
            try
            {
                ThemeTokens.SetTheme(ThemeTokens.ThemeLightValue);
                ThemeTokens.SetAccent(accent);

                Assert.True(ContrastRatio(ThemeTokens.ColorAccentText, ThemeTokens.ColorSurface) >= 4.5);
                Assert.True(ContrastRatio(ThemeTokens.ColorAccentText, ThemeTokens.ColorBackground) >= 4.5);
                Assert.True(ContrastRatio(ThemeTokens.ColorAccentText, ThemeTokens.ColorAccentSoft) >= 4.5);
            }
            finally
            {
                ThemeTokens.SetTheme(beforeTheme);
                ThemeTokens.SetAccent("#3B6CE3");
            }
        }

        [Theory]
        [InlineData(ThemeTokens.ThemeLightValue)]
        [InlineData(ThemeTokens.ThemeDarkValue)]
        public void PresetPrimaryButtonsMeetFourPointFiveContrastWithButtonLabel(string theme)
        {
            string beforeTheme = ThemeTokens.CurrentTheme;
            try
            {
                ThemeTokens.SetTheme(theme);
                string[] accents =
                {
                    "#" + ThemeTokens.AccentGrass.Substring(3),
                    "#" + ThemeTokens.AccentLava.Substring(3),
                    "#F8FAFC",
                    "#3B6CE3"
                };
                foreach (string accent in accents)
                {
                    ThemeTokens.SetAccent(accent);
                    Assert.True(
                        ContrastRatio(ThemeTokens.ColorOnAccent, ThemeTokens.ColorAccent) >= 4.5,
                        theme + " " + accent + " fg=" + ThemeTokens.ColorOnAccent);
                }
            }
            finally
            {
                ThemeTokens.SetTheme(beforeTheme);
                ThemeTokens.SetAccent("#3B6CE3");
            }
        }

        private static double ContrastRatio(string fgHex, string bgHex)
        {
            double l1 = Luminance(fgHex);
            double l2 = Luminance(bgHex);
            return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
        }

        private static double Luminance(string argb)
        {
            int offset = argb.Length == 9 ? 3 : 1;
            int r = int.Parse(argb.Substring(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int g = int.Parse(argb.Substring(offset + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int b = int.Parse(argb.Substring(offset + 4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
        }

        private static double Linear(int value)
        {
            double s = value / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
    }
}
