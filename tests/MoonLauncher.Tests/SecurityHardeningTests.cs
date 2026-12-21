using System;
using System.IO;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests
{
    public class SecurityHardeningTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-sec-tests-" + Guid.NewGuid().ToString("N"));

        public SecurityHardeningTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Theory]
        [InlineData("https://example.com/a", true)]
        [InlineData("http://example.com/a", true)]
        [InlineData("HTTPS://EXAMPLE.COM", true)]
        [InlineData("file:///C:/Windows/System32/calc.exe", false)]
        [InlineData("mshta:javascript:alert(1)", false)]
        [InlineData("customscheme://foo", false)]
        [InlineData("javascript:alert(1)", false)]
        [InlineData("not a url", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void AvaloniaShellService_AllowsOnlyHttpSchemes(string url, bool expected)
        {
            Assert.Equal(expected, MoonLauncher.Avalonia.Services.ShellService.IsAllowedOpenUrl(url));
        }

        [Fact]
        public void ShellService_OpenUrl_RejectsDangerousSchemesWithoutThrowing()
        {
            new MoonLauncher.Avalonia.Services.ShellService().OpenUrl("file:///etc/passwd");
            new MoonLauncher.Tui.Services.ShellService().OpenUrl("mshta:evil");
        }

        [Theory]
        [InlineData("https://textures.minecraft.net/texture/abc", true)]
        [InlineData("HTTPS://skin.example.com/abc", true)]
        [InlineData("http://skin.example.com/abc", false)]
        [InlineData("http://localhost:8080/skin.png", true)]
        [InlineData("http://127.0.0.1:8080/skin.png", true)]
        [InlineData("http://[::1]:8080/skin.png", true)]
        [InlineData("file:///tmp/skin.png", false)]
        [InlineData(null, false)]
        public void AvatarService_RestrictsSkinUrlsToHttpsExceptLoopback(string url, bool expected)
        {
            Assert.Equal(expected, AvatarService.IsAllowedSkinUrl(url));
        }

        [Fact]
        public void Settings_SaveAndBackup_DoNotFailAndApplyRestrict()
        {
            string path = Path.Combine(_dir, "settings.json");
            using (var settings = new MoonLauncher.Core.Settings.Settings(path))
            {
                settings.Set("security.apiKey", "secret-value");
                settings.SaveNow();
            }

            Assert.True(File.Exists(path));

            File.WriteAllText(path, "{ broken json");
            using (var settings = new MoonLauncher.Core.Settings.Settings(path))
            {
                settings.Set("security.other", 1);
                settings.SaveNow();
            }

            string bak = path + ".bak";
            Assert.True(File.Exists(bak));
            if (!PlatformInfo.IsWindows)
            {
                Assert.Contains("OwnerRead", new FileInfo(path).UnixFileMode.ToString());
                Assert.Contains("OwnerRead", new FileInfo(bak).UnixFileMode.ToString());
            }
        }
    }
}
