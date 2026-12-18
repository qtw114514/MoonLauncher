using System;
using System.Globalization;
using System.IO;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class GameLanguageTests : IDisposable
    {
        private readonly string _dir;

        public GameLanguageTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-gamelang-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            GameLanguage.SystemCultureOverride = null;
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        private static readonly DateTime ModernRelease = new DateTime(2023, 6, 1);
        private static readonly DateTime LegacyRelease = new DateTime(2017, 9, 18);

        [Theory]
        [InlineData("zh-CN", "zh_cn")]
        [InlineData("zh-Hans-CN", "zh_cn")]
        [InlineData("zh-SG", "zh_cn")]
        [InlineData("zh-TW", "zh_tw")]
        [InlineData("zh-Hant", "zh_tw")]
        [InlineData("zh-HK", "zh_hk")]
        [InlineData("en-GB", "en_gb")]
        [InlineData("pt-BR", "pt_br")]
        [InlineData("ja-JP", "ja_jp")]
        public void EnsureSystemLanguageWritesMappedLocaleOnFirstLaunch(string cultureName, string expected)
        {
            GameLanguage.SystemCultureOverride = () => CultureInfo.GetCultureInfo(cultureName);

            GameLanguage.EnsureSystemLanguage(_dir, ModernRelease);

            Assert.Equal("lang:" + expected, File.ReadAllText(Path.Combine(_dir, "options.txt")).Trim());
        }

        [Theory]
        [InlineData("zh-CN", "zh_CN")]
        [InlineData("zh-Hans-CN", "zh_CN")]
        [InlineData("zh-TW", "zh_TW")]
        [InlineData("zh-HK", "zh_TW")]
        [InlineData("en-GB", "en_GB")]
        [InlineData("pt-BR", "pt_BR")]
        [InlineData("ja-JP", "ja_JP")]
        public void EnsureSystemLanguageUsesMixedCaseForPre113(string cultureName, string expected)
        {
            GameLanguage.SystemCultureOverride = () => CultureInfo.GetCultureInfo(cultureName);

            GameLanguage.EnsureSystemLanguage(_dir, LegacyRelease);

            Assert.Equal("lang:" + expected, File.ReadAllText(Path.Combine(_dir, "options.txt")).Trim());
        }

        [Fact]
        public void EnsureSystemLanguageAppendsWithoutClobberingExistingOptions()
        {
            GameLanguage.SystemCultureOverride = () => CultureInfo.GetCultureInfo("zh-Hans-CN");
            string path = Path.Combine(_dir, "options.txt");
            File.WriteAllText(path, "fov:0.75\r\nrenderDistance:12\r\n");

            GameLanguage.EnsureSystemLanguage(_dir, ModernRelease);

            string text = File.ReadAllText(path);
            Assert.Contains("fov:0.75", text);
            Assert.Contains("renderDistance:12", text);
            Assert.EndsWith("lang:zh_cn\n", text.Replace("\r\n", "\n"));
        }

        [Fact]
        public void EnsureSystemLanguageKeepsExplicitUserChoice()
        {
            GameLanguage.SystemCultureOverride = () => CultureInfo.GetCultureInfo("zh-CN");
            string path = Path.Combine(_dir, "options.txt");
            File.WriteAllText(path, "lang:en_us\nfov:0.8\n");

            GameLanguage.EnsureSystemLanguage(_dir, ModernRelease);

            Assert.Equal("lang:en_us\nfov:0.8\n", File.ReadAllText(path));
        }
    }
}
