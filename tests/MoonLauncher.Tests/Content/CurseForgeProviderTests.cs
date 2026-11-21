using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class CurseForgeProviderTests
    {
        private const string SearchUrl = "https://api.curseforge.com/v1/mods/search?gameId=432&classId=6"
            + "&sortField=1&sortOrder=desc&index=0&pageSize=20&searchFilter=sodium&gameVersion=1.20.1";

        [Fact]
        public async Task MissingKeyDisablesSource()
        {
            var provider = new CurseForgeProvider(new FakeHttpClient(), "  ");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => provider.SearchAsync("sodium", null, ContentProjectType.Mod, CancellationToken.None));

            Assert.Equal("未填写 CurseForge API Key，CurseForge 源已禁用。可在设置里填写自己的 Key 后启用", ex.Message);
        }

        [Fact]
        public async Task SearchParsesData()
        {
            var fake = new FakeHttpClient();
            fake.Texts[SearchUrl] =
                "{\"data\":[{\"id\":238222,\"name\":\"Sodium\",\"summary\":\"optimization\","
                + "\"authors\":[{\"name\":\"jellysquid\"}],\"downloadCount\":2000000,"
                + "\"logo\":{\"thumbnailUrl\":\"https://cdn.test/logo.png\"},"
                + "\"links\":{\"websiteUrl\":\"https://www.curseforge.com/minecraft/mc-mods/sodium\"},"
                + "\"latestFilesIndexes\":[{\"gameVersion\":\"1.20.1\",\"modLoader\":4},"
                + "{\"gameVersion\":\"Forge\",\"modLoader\":1}]}]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            var hits = await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, CancellationToken.None);

            var hit = Assert.Single(hits);
            Assert.Equal(ContentSource.CurseForge, hit.Source);
            Assert.Equal("238222", hit.ProjectId);
            Assert.Equal("Sodium", hit.Name);
            Assert.Equal("jellysquid", hit.Author);
            Assert.Equal(2000000, hit.Downloads);
            Assert.Equal("https://cdn.test/logo.png", hit.IconUrl);
            Assert.Equal(new[] { "1.20.1" }, hit.GameVersions);
        }

        [Fact]
        public async Task GetFilesByIdsResolvesDownloadUrls()
        {
            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.curseforge.com/v1/mods/files"] = JNode.Parse(
                "{\"data\":[{\"id\":22,\"modId\":7,\"fileName\":\"mod.jar\",\"displayName\":\"Mod 1.0\","
                + "\"downloadUrl\":\"https://cf.test/mod.jar\",\"fileLength\":10,\"releaseType\":1,"
                + "\"hashes\":[{\"algo\":1,\"value\":\"abc\"}],\"gameVersions\":[\"1.20.1\",\"Forge\"]},"
                + "{\"id\":33,\"modId\":8,\"fileName\":\"closed.jar\",\"downloadUrl\":null,"
                + "\"fileLength\":5,\"releaseType\":3,\"hashes\":[],\"gameVersions\":[] }]}");
            var provider = new CurseForgeProvider(fake, "key-1");

            var map = await provider.GetFilesByIdsAsync(new[] { "22", "33" }, CancellationToken.None);

            Assert.Equal(2, map.Count);
            Assert.Equal("https://cf.test/mod.jar", map["22"].Url);
            Assert.Equal("abc", map["22"].Sha1);
            Assert.Equal("release", map["22"].ReleaseType);
            Assert.Equal(new[] { "1.20.1" }, map["22"].GameVersions);
            Assert.Equal(new[] { "Forge" }, map["22"].Loaders);

            // downloadUrl 为 null 时按 forgecdn 规则拼 CDN 地址
            Assert.Equal(
                "https://edge.forgecdn.net/files/0/33/closed.jar",
                map["33"].Url);
            Assert.Equal("alpha", map["33"].ReleaseType);
        }

        [Fact]
        public async Task LoaderFilterUsesKeyFromCurrentSetting()
        {
            string url = SearchUrl + "&modLoaderType=4";
            var inner = new FakeHttpClient();
            inner.Texts[url] = "{\"data\":[]}";
            var fake = new HeaderCaptureHttpClient(inner);
            string key = "key-1";
            var provider = new CurseForgeProvider(fake, () => key);

            await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, MoonLauncher.Core.Game.VersionLoader.Fabric, CancellationToken.None);
            key = "key-2";
            await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, MoonLauncher.Core.Game.VersionLoader.Fabric, CancellationToken.None);

            Assert.Equal(new[] { "key-1", "key-2" }, fake.Keys);
        }

        private sealed class HeaderCaptureHttpClient : IHttpClient
        {
            private readonly IHttpClient _inner;

            internal HeaderCaptureHttpClient(IHttpClient inner)
            {
                _inner = inner;
            }

            internal readonly List<string> Keys = new List<string>();

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
            {
                Keys.Add(headers["x-api-key"]);
                return _inner.GetJsonAsync(url, headers);
            }

            public Task<JNode> GetJsonAsync(string url) { return _inner.GetJsonAsync(url); }
            public Task<string> GetStringAsync(string url) { return _inner.GetStringAsync(url); }
            public Task<byte[]> GetBytesAsync(string url) { return _inner.GetBytesAsync(url); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { return _inner.DownloadFileAsync(url, path, progress, cancellationToken); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { return _inner.PostJsonAsync(url, body, headers); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { return _inner.PostFormAsync(url, form, headers); }
        }
    }
}
