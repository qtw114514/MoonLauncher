using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Game.Loaders
{
    public sealed class FabricApiInstallerTests : IDisposable
    {
        private const string McVersion = "1.20.1";
        private const string VersionsUrl =
            "https://api.modrinth.com/v2/project/fabric-api/version?game_versions=%5B%221.20.1%22%5D&loaders=%5B%22fabric%22%5D";
        private const string FileUrl = "https://cdn.modrinth.com/data/P7dR8mSH/fabric-api.jar";

        private readonly string _gameDir;
        private readonly FakeHttpClient _http;
        private readonly InstallService _service;

        public FabricApiInstallerTests()
        {
            _gameDir = Path.Combine(Path.GetTempPath(), "ml-fabricapi-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_gameDir);
            _http = new FakeHttpClient();
            var racing = new RacingDownloader((url, ct) =>
            {
                byte[] blob;
                return _http.Blobs.TryGetValue(url, out blob)
                    ? Task.FromResult<Stream>(new MemoryStream(blob))
                    : Task.FromException<Stream>(new System.Net.Http.HttpRequestException("no fake blob for " + url));
            });
            _service = new InstallService(_http, racing, new Downloader(_http, null), _gameDir, null, null);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_gameDir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task InstallsLatestMatchingFabricApiIntoModsDir()
        {
            byte[] jar = Encoding.UTF8.GetBytes("fabric-api-jar");
            _http.Texts[VersionsUrl] = "[{\"id\":\"v1\",\"version_number\":\"0.92.2\",\"version_type\":\"release\","
                + "\"files\":[{\"url\":\"" + FileUrl + "\",\"filename\":\"fabric-api-0.92.2+1.20.1.jar\",\"primary\":true,"
                + "\"size\":" + jar.Length + ",\"hashes\":{\"sha1\":\"" + FileHash.Sha1Hex(jar) + "\"}}]}]";
            _http.Blobs[FileUrl] = jar;
            // 缺省镜像优先，cdn.modrinth.com 会展开出 MCIM 镜像候选
            _http.Blobs["https://mod.mcimirror.top/data/P7dR8mSH/fabric-api.jar"] = jar;

            await _service.InstallFabricApiAsync(McVersion, McVersion + "-fabric-0.16.0", CancellationToken.None);

            // 缺省 launch.isolation=none，mods 落在游戏根目录
            string target = Path.Combine(_gameDir, "mods", "fabric-api-0.92.2+1.20.1.jar");
            Assert.Equal("fabric-api-jar", File.ReadAllText(target));
        }

        [Fact]
        public async Task NoMatchingBuildThrowsReadableError()
        {
            _http.Texts[VersionsUrl] = "[]";

            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => _service.InstallFabricApiAsync(McVersion, McVersion + "-fabric-0.16.0", CancellationToken.None));
            Assert.Contains(string.Format(L.Loaders.FabricApiNoMatch, McVersion), error.Message);
        }
    }
}
