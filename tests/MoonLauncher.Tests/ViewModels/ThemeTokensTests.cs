using System;
using System.Globalization;
using MoonLauncher.ViewModels.Ui;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class ThemeTokensTests
    {
        private const string DefaultAccent = "#3B6CE3";

        [Fact]
        public void AccentChangeDerivesSemanticColorsForCurrentTheme()
        {
            string beforeTheme = ThemeTokens.CurrentTheme;
            try
            {
                ThemeTokens.SetTheme(ThemeTokens.ThemeLightValue);
                ThemeTokens.SetAccent("#228E4C");
                ThemeTokens.SetAccent("#3b6ce3");

                Assert.Equal("#FF3B6CE3", ThemeTokens.ColorAccent);
                Assert.Equal("#FF2E54B1", ThemeTokens.ColorAccentPressed);
                Assert.Equal("#FFFFFFFF", ThemeTokens.ColorOnAccent);
                Assert.NotEqual(ThemeTokens.ColorAccent, ThemeTokens.ColorAccentHover);
                Assert.NotEqual(ThemeTokens.ColorAccent, ThemeTokens.ColorAccentSoft);
                Assert.NotEqual(ThemeTokens.ColorAccent, ThemeTokens.ColorAccentText);
                Assert.True(ContrastRatio(ThemeTokens.ColorAccentText, ThemeTokens.ColorAccentSoft) >= 4.5);

                ThemeTokens.SetTheme(ThemeTokens.ThemeDarkValue);
                Assert.True(ContrastRatio(ThemeTokens.ColorAccentText, ThemeTokens.ColorAccentSoft) >= 4.5);
                Assert.True(ContrastRatio(ThemeTokens.ColorTextPrimary, ThemeTokens.ColorSurface) >= 7.0);
            }
            finally
            {
                ThemeTokens.SetTheme(beforeTheme);
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Fact]
        public void BrightAccentSwitchesOnAccentToDarkInk()
        {
            try
            {
                ThemeTokens.SetAccent("#F5E663");
                Assert.Equal("#FF11151E", ThemeTokens.ColorOnAccent);

                ThemeTokens.SetAccent("#3B6CE3");
                Assert.Equal("#FFFFFFFF", ThemeTokens.ColorOnAccent);
            }
            finally
            {
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Fact]
        public void AccentPressedUsesExpectedRounding()
        {
            try
            {
                ThemeTokens.SetAccent("#010203");

                Assert.Equal("#FF010202", ThemeTokens.ColorAccentPressed);
            }
            finally
            {
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Fact]
        public void EightPresetsCanBeAppliedWithReadableContainersInBothThemes()
        {
            string beforeTheme = ThemeTokens.CurrentTheme;
            try
            {
                Assert.Equal(8, ThemeTokens.AccentPresets.Length);

                string[] themes = { ThemeTokens.ThemeLightValue, ThemeTokens.ThemeDarkValue };
                for (int t = 0; t < themes.Length; t++)
                {
                    ThemeTokens.SetTheme(themes[t]);
                    foreach (string preset in ThemeTokens.AccentPresets)
                    {
                        string accent = "#" + preset.Substring(3);
                        Assert.True(ThemeTokens.TrySetAccent(accent));
                        Assert.Equal(preset, ThemeTokens.ColorAccent);
                        Assert.True(ContrastRatio(ThemeTokens.ColorAccentText, ThemeTokens.ColorAccentSoft) >= 4.0);
                    }
                }
            }
            finally
            {
                ThemeTokens.SetTheme(beforeTheme);
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("3B6CE3")]
        [InlineData("#123")]
        [InlineData("#GG0000")]
        [InlineData("#FF3B6CE3")]
        public void InvalidAccentIsRejectedWithoutChangingTheme(string accent)
        {
            try
            {
                ThemeTokens.SetAccent(DefaultAccent);
                int changes = 0;
                EventHandler handler = delegate { changes++; };
                ThemeTokens.ThemeChanged += handler;

                try
                {
                    Assert.False(ThemeTokens.IsValidAccent(accent));
                    Assert.False(ThemeTokens.TrySetAccent(accent));
                    Assert.Throws<ArgumentException>(() => ThemeTokens.SetAccent(accent));
                    Assert.Equal("#FF3B6CE3", ThemeTokens.ColorAccent);
                    Assert.Equal(0, changes);
                }
                finally
                {
                    ThemeTokens.ThemeChanged -= handler;
                }
            }
            finally
            {
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Fact]
        public void AccentChangeNotifiesOnceAndSameValueDoesNotNotify()
        {
            try
            {
                ThemeTokens.SetAccent(DefaultAccent);
                int changes = 0;
                EventHandler handler = delegate { changes++; };
                ThemeTokens.ThemeChanged += handler;

                try
                {
                    Assert.True(ThemeTokens.TrySetAccent(" #228e4c "));
                    Assert.Equal(1, changes);
                    Assert.Equal("#FF228E4C", ThemeTokens.ColorAccent);

                    Assert.True(ThemeTokens.TrySetAccent("#228E4C"));
                    Assert.Equal(1, changes);
                }
                finally
                {
                    ThemeTokens.ThemeChanged -= handler;
                }
            }
            finally
            {
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Fact]
        public void ToastUsesDesignDuration()
        {
            Assert.Equal(2.8, ThemeTokens.NotificationSeconds);
            Assert.Equal(ThemeTokens.NotificationSeconds, ThemeTokens.ToastSeconds);
        }

        [Fact]
        public void ThemeSwitchAppliesDarkSnapshotAndRestoresLight()
        {
            ThemeTokens.SetTheme(ThemeTokens.ThemeLightValue);
            string lightBackground = ThemeTokens.ColorBackground;
            string lightAccentSoft = ThemeTokens.ColorAccentSoft;
            int changes = 0;
            EventHandler handler = delegate { changes++; };
            ThemeTokens.ThemeChanged += handler;

            try
            {
                Assert.True(ThemeTokens.SetTheme(ThemeTokens.ThemeDarkValue));
                Assert.Equal(ThemeTokens.ThemeDarkValue, ThemeTokens.CurrentTheme);
                Assert.Equal(ClassicDarkTokens.ColorBackground, ThemeTokens.ColorBackground);
                Assert.Equal(ClassicDarkTokens.ColorTextPrimary, ThemeTokens.ColorTextPrimary);
                Assert.NotEqual(lightAccentSoft, ThemeTokens.ColorAccentSoft);
                Assert.True(changes >= 1);

                Assert.True(ThemeTokens.SetTheme(ThemeTokens.ThemeLightValue));
                Assert.Equal(lightBackground, ThemeTokens.ColorBackground);
                Assert.Equal(lightAccentSoft, ThemeTokens.ColorAccentSoft);
            }
            finally
            {
                ThemeTokens.ThemeChanged -= handler;
                ThemeTokens.SetTheme(ThemeTokens.ThemeLightValue);
            }
        }

        [Fact]
        public void ThemeSwitchRejectsUnknownValue()
        {
            string before = ThemeTokens.CurrentTheme;
            try
            {
                Assert.False(ThemeTokens.SetTheme("neon"));
                Assert.Equal(before, ThemeTokens.CurrentTheme);
            }
            finally
            {
                ThemeTokens.SetTheme(before);
            }
        }

        [Fact]
        public void InteractiveHoverAndPressedRemainDistinctFromAllSurfaces()
        {
            string before = ThemeTokens.CurrentTheme;
            try
            {
                string[] themes = { ThemeTokens.ThemeLightValue, ThemeTokens.ThemeDarkValue };
                for (int i = 0; i < themes.Length; i++)
                {
                    ThemeTokens.SetTheme(themes[i]);
                    Assert.True(ColorDistance(ThemeTokens.ColorControlHover, ThemeTokens.ColorSidebar) >= 12);
                    Assert.True(ColorDistance(ThemeTokens.ColorControlHover, ThemeTokens.ColorSurface) >= 12);
                    Assert.True(ColorDistance(ThemeTokens.ColorControlHover, ThemeTokens.ColorSurfaceSubtle) >= 12);
                    Assert.True(ColorDistance(ThemeTokens.ColorControlPressed, ThemeTokens.ColorControlHover) >= 10);
                    Assert.Equal("#00" + ThemeTokens.ColorControlHover.Substring(3), ThemeTokens.ColorControlHoverTransparent);
                    Assert.Equal("#00" + ThemeTokens.ColorLine.Substring(3), ThemeTokens.ColorBorderTransparent);
                    Assert.Equal("#00" + ThemeTokens.ColorDanger.Substring(3), ThemeTokens.ColorDangerTransparent);
                }
            }
            finally
            {
                ThemeTokens.SetTheme(before);
            }
        }

        private static double ColorDistance(string hexA, string hexB)
        {
            int offsetA = hexA.Length == 9 ? 3 : 1;
            int offsetB = hexB.Length == 9 ? 3 : 1;
            int dr = int.Parse(hexA.Substring(offsetA, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                - int.Parse(hexB.Substring(offsetB, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int dg = int.Parse(hexA.Substring(offsetA + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                - int.Parse(hexB.Substring(offsetB + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int db = int.Parse(hexA.Substring(offsetA + 4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                - int.Parse(hexB.Substring(offsetB + 4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        private static double ContrastRatio(string fgHex, string bgHex)
        {
            double l1 = Luminance(fgHex);
            double l2 = Luminance(bgHex);
            double bright = Math.Max(l1, l2);
            double dark = Math.Min(l1, l2);
            return (bright + 0.05) / (dark + 0.05);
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
