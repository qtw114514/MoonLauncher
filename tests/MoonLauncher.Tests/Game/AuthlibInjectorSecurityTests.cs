using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class AuthlibInjectorSecurityTests : IDisposable
    {
        private const string MetadataUrl = "https://authlib-injector.yushi.moe/artifact/latest.json";
        private readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task MissingSha256IsRejectedWithoutReturningOrDownloadingJar()
        {
            string gameDir = Path.Combine(_dir, "game");
            var http = new FakeHttpClient();
            http.Texts[MetadataUrl] = "{\"version\":\"1.2.8\",\"build_number\":7,\"checksums\":{}}";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var injector = new AuthlibInjector(http, new Downloader(http, settings), gameDir, settings);

            await Assert.ThrowsAsync<IOException>(() => injector.EnsureJarAsync(CancellationToken.None));

            Assert.Null(injector.ExistingJarPath);
            Assert.False(File.Exists(Path.Combine(gameDir, "authlib-injector", "authlib-injector-1.2.8.jar")));
            Assert.DoesNotContain(http.RequestedUrls, url => url.EndsWith(".jar", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task InvalidSha256HexIsRejected()
        {
            var http = new FakeHttpClient();
            http.Texts[MetadataUrl] = "{\"version\":\"1.2.8\",\"build_number\":7,\"checksums\":{\"sha256\":\"not-hex\"}}";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var injector = new AuthlibInjector(http, new Downloader(http, settings), Path.Combine(_dir, "game"), settings);

            await Assert.ThrowsAsync<IOException>(() => injector.EnsureJarAsync(CancellationToken.None));

            Assert.Null(injector.ExistingJarPath);
        }

        [Fact]
        public async Task TraversalVersionIsRejectedWithoutWritingOutsideDirectory()
        {
            string gameDir = Path.Combine(_dir, "game");
            var http = new FakeHttpClient();
            http.Texts[MetadataUrl] = "{\"version\":\"x/../../evil\",\"build_number\":7,"
                + "\"checksums\":{\"sha256\":\"" + new string('a', 64) + "\"}}";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var injector = new AuthlibInjector(http, new Downloader(http, settings), gameDir, settings);

            await Assert.ThrowsAsync<IOException>(() => injector.EnsureJarAsync(CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(_dir, "evil.jar")));
            Assert.False(File.Exists(Path.Combine(gameDir, "evil.jar")));
            Assert.False(Directory.Exists(Path.Combine(gameDir, "authlib-injector")));
            Assert.Null(injector.ExistingJarPath);
            Assert.DoesNotContain(http.RequestedUrls, url => url.EndsWith(".jar", StringComparison.OrdinalIgnoreCase));
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_dir))
                {
                    Directory.Delete(_dir, true);
                }
            }
            catch
            {
            }
        }
    }
}
