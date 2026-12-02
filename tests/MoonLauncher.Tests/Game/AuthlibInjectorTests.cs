using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class AuthlibInjectorTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-authlib-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task OfficialOnlyUsesOfficialMetadataAndArtifact()
        {
            byte[] jar = Encoding.UTF8.GetBytes("authlib-jar");
            string hash;
            using (SHA256 sha = SHA256.Create())
            {
                hash = BitConverter.ToString(sha.ComputeHash(jar)).Replace("-", string.Empty).ToLowerInvariant();
            }

            const string metadataUrl = "https://authlib-injector.yushi.moe/artifact/latest.json";
            const string jarUrl = "https://authlib-injector.yushi.moe/artifact/7/authlib-injector-1.jar";
            var http = new FakeHttpClient();
            http.Texts[metadataUrl] = "{\"version\":\"1\",\"build_number\":7,\"checksums\":{\"sha256\":\"" + hash + "\"}}";
            http.Blobs[jarUrl] = jar;
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            settings.Set("download.gameSource", MirrorRules.ModeOfficialOnly);
            var injector = new AuthlibInjector(http, new Downloader(http, settings), Path.Combine(_dir, "game"), settings);

            string path = await injector.EnsureJarAsync(CancellationToken.None);

            Assert.Equal(jar, File.ReadAllBytes(path));
            Assert.Contains(metadataUrl, http.RequestedUrls);
            Assert.Contains(jarUrl, http.RequestedUrls);
            Assert.DoesNotContain(http.RequestedUrls, url => url.IndexOf("bmclapi", StringComparison.OrdinalIgnoreCase) >= 0);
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
    }
}
