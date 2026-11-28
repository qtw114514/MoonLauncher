using System;
using MoonLauncher.ViewModels.Ui;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class ThemeTokensTests
    {
        private const string DefaultAccent = "#93A7FF";

        [Fact]
        public void AccentChangeDerivesCssColors()
        {
            try
            {
                ThemeTokens.SetAccent("#63B850");
                ThemeTokens.SetAccent("#93a7ff");

                Assert.Equal("#FF93A7FF", ThemeTokens.ColorAccent);
                Assert.Equal("#E093A7FF", ThemeTokens.ColorAccentHover);
                Assert.Equal("#FF7382C7", ThemeTokens.ColorAccentPressed);
                Assert.Equal("#2493A7FF", ThemeTokens.ColorAccentSoft);
                Assert.Equal("#3893A7FF", ThemeTokens.ColorAccentSoft2);
            }
            finally
            {
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Fact]
        public void AccentPressedUsesJavaScriptRounding()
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
        public void EightPresetsCanBeApplied()
        {
            try
            {
                Assert.Equal(8, ThemeTokens.AccentPresets.Length);

                foreach (string preset in ThemeTokens.AccentPresets)
                {
                    string accent = "#" + preset.Substring(3);
                    Assert.True(ThemeTokens.TrySetAccent(accent));
                    Assert.Equal(preset, ThemeTokens.ColorAccent);
                }
            }
            finally
            {
                ThemeTokens.SetAccent(DefaultAccent);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("93A7FF")]
        [InlineData("#123")]
        [InlineData("#GG0000")]
        [InlineData("#FF93A7FF")]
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
                    Assert.Equal("#FF93A7FF", ThemeTokens.ColorAccent);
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
                    Assert.True(ThemeTokens.TrySetAccent(" #63b850 "));
                    Assert.Equal(1, changes);
                    Assert.Equal("#FF63B850", ThemeTokens.ColorAccent);

                    Assert.True(ThemeTokens.TrySetAccent("#63B850"));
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
            string lightBackground = ThemeTokens.ColorBackground;
            int changes = 0;
            EventHandler handler = delegate { changes++; };
            ThemeTokens.ThemeChanged += handler;

            try
            {
                Assert.True(ThemeTokens.SetTheme(ThemeTokens.ThemeDarkValue));
                Assert.Equal(ThemeTokens.ThemeDarkValue, ThemeTokens.CurrentTheme);
                Assert.Equal(ClassicDarkTokens.ColorBackground, ThemeTokens.ColorBackground);
                Assert.Equal(ClassicDarkTokens.ColorTextPrimary, ThemeTokens.ColorTextPrimary);
                Assert.True(changes >= 1);

                Assert.True(ThemeTokens.SetTheme(ThemeTokens.ThemeLightValue));
                Assert.Equal(lightBackground, ThemeTokens.ColorBackground);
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
    }
}
