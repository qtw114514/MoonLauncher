using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class CurseForgeProviderTests
    {
        private const string SearchUrl = "https://api.curseforge.com/v1/mods/search?gameId=432&classId=6"
            + "&sortField=1&sortOrder=desc&index=0&pageSize=50&searchFilter=sodium&gameVersion=1.20.1";

        [Fact]
        public async Task CategoryFilterResolvesIdsAndParsesNormalizedCategories()
        {
            const string categoriesUrl = "https://api.curseforge.com/v1/categories?gameId=432&classId=6";
            var fake = new FakeHttpClient();
            fake.Texts[categoriesUrl] = "{\"data\":["
                + "{\"id\":412,\"name\":\"Technology\",\"slug\":\"technology\"},"
                + "{\"id\":999,\"name\":\"Automation\",\"slug\":\"automation\",\"parentCategoryId\":412}]}";
            fake.Texts[SearchUrl + "&categoryIds=412,999"] =
                "{\"data\":[{\"id\":238222,\"name\":\"Sodium\",\"summary\":\"tech\","
                + "\"categories\":[{\"id\":412,\"slug\":\"technology\"},{\"id\":419,\"slug\":\"magic\"}],"
                + "\"latestFilesIndexes\":[{\"gameVersion\":\"1.20.1\"}]}]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            ContentSearchPage page = await provider.SearchPageAsync("sodium", "1.20.1", ContentProjectType.Mod, VersionLoader.Vanilla, null, "technology", 0, CancellationToken.None);

            SearchHit hit = Assert.Single(page.Hits);
            Assert.Equal(new[] { "technology", "magic" }, hit.Categories);
        }

        [Fact]
        public async Task CategoryLookupFailureStillSearchesWithoutCategoryFilter()
        {
            var fake = new FakeHttpClient();
            fake.Texts[SearchUrl] = "{\"data\":[{\"id\":1,\"name\":\"Sodium\",\"latestFilesIndexes\":[]}]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            ContentSearchPage page = await provider.SearchPageAsync("sodium", "1.20.1", ContentProjectType.Mod, VersionLoader.Vanilla, null, "magic", 0, CancellationToken.None);

            Assert.Single(page.Hits);
            Assert.Contains(SearchUrl, fake.RequestedUrls);
        }

        [Fact]
        public async Task MissingKeyDisablesSource()
        {
            var provider = new CurseForgeProvider(new FakeHttpClient(), "  ");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => provider.SearchAsync("sodium", null, ContentProjectType.Mod, 0, CancellationToken.None));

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

            var hits = await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, 0, CancellationToken.None);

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
        public async Task WorldSearchUsesWorldsClassId()
        {
            var fake = new FakeHttpClient();
            string url = "https://api.curseforge.com/v1/mods/search?gameId=432&classId=17"
                + "&sortField=1&sortOrder=desc&index=0&pageSize=50";
            fake.Texts[url] = "{\"data\":[]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            var hits = await provider.SearchAsync(null, null, ContentProjectType.World,
                MoonLauncher.Core.Game.VersionLoader.Vanilla, 0, CancellationToken.None);

            Assert.Empty(hits);
            Assert.Equal(url, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task SearchPassesSortToSortField()
        {
            var fake = new FakeHttpClient();
            string url = "https://api.curseforge.com/v1/mods/search?gameId=432&classId=6"
                + "&sortField=6&sortOrder=desc&index=0&pageSize=50";
            fake.Texts[url] = "{\"data\":[]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod,
                MoonLauncher.Core.Game.VersionLoader.Vanilla, ContentSortOrder.Downloads, 0, CancellationToken.None);

            Assert.Empty(hits);
            Assert.Equal(url, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task GetFilesByIdsResolvesDownloadUrls()
        {
            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.curseforge.com/v1/mods/files"] = JNode.Parse(
                "{\"data\":[{\"id\":22,\"modId\":7,\"fileName\":\"mod.jar\",\"displayName\":\"Mod 1.0\","
                + "\"downloadUrl\":\"https://cf.test/mod.jar\",\"fileLength\":10,\"releaseType\":1,"
                + "\"fileDate\":\"2024-03-04T05:06:07Z\","
                + "\"hashes\":[{\"algo\":1,\"value\":\"abc\"}],\"gameVersions\":[\"1.20.1\",\"Forge\"]},"
                + "{\"id\":33,\"modId\":8,\"fileName\":\"closed.jar\",\"downloadUrl\":null,"
                + "\"fileLength\":5,\"releaseType\":3,\"hashes\":[],\"gameVersions\":[] }]}");
            var provider = new CurseForgeProvider(fake, "key-1");

            var map = await provider.GetFilesByIdsAsync(new[] { "22", "33" }, CancellationToken.None);

            Assert.Equal(2, map.Count);
            Assert.Equal("https://cf.test/mod.jar", map["22"].Url);
            Assert.Equal("abc", map["22"].Sha1);
            Assert.Equal("release", map["22"].ReleaseType);
            Assert.Equal(new DateTimeOffset(2024, 3, 4, 5, 6, 7, TimeSpan.Zero), map["22"].PublishTime);
            Assert.Null(map["33"].PublishTime);
            Assert.Equal(new[] { "1.20.1" }, map["22"].GameVersions);
            Assert.Equal(new[] { "Forge" }, map["22"].Loaders);

            Assert.Equal(
                "https://edge.forgecdn.net/files/0/33/closed.jar",
                map["33"].Url);
            Assert.Equal(
                "https://mediafilez.forgecdn.net/files/0/33/closed.jar",
                Assert.Single(map["33"].AltUrls));
            Assert.Equal("alpha", map["33"].ReleaseType);
            Assert.Empty(map["22"].AltUrls);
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

            await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, MoonLauncher.Core.Game.VersionLoader.Fabric, 0, CancellationToken.None);
            key = "key-2";
            await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, MoonLauncher.Core.Game.VersionLoader.Fabric, 0, CancellationToken.None);

            Assert.Equal(new[] { "key-1", "key-2" }, fake.Keys);
        }

        [Fact]
        public async Task SearchWithoutKeyUsesMirrorWhenEnabled()
        {
            string mirrorUrl = "https://mod.mcimirror.top/curseforge/v1/mods/search?gameId=432&classId=6"
                + "&sortField=1&sortOrder=desc&index=0&pageSize=50&searchFilter=sodium";
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "{\"data\":[{\"id\":238222,\"name\":\"Sodium\",\"downloadCount\":1}]}";
            var provider = new CurseForgeProvider(fake, string.Empty, () => true);

            var hits = await provider.SearchAsync("sodium", null, ContentProjectType.Mod, 0, CancellationToken.None);

            Assert.Single(hits);
            Assert.Equal(mirrorUrl, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task KeyDefaultsToOfficialBeforeMirror()
        {
            string officialUrl = "https://api.curseforge.com/v1/mods/search?gameId=432&classId=6"
                + "&sortField=1&sortOrder=desc&index=0&pageSize=50";
            var fake = new FakeHttpClient();
            fake.Texts[officialUrl] = "{\"data\":[{\"id\":8,\"name\":\"Official\"}]}";
            var provider = new CurseForgeProvider(fake, "key-1", () => true);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None);

            Assert.Equal("Official", Assert.Single(hits).Name);
            Assert.Equal(officialUrl, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task ExplicitMirrorFirstUsesMirrorBeforeOfficial()
        {
            string mirrorUrl = "https://mod.mcimirror.top/curseforge/v1/mods/search?gameId=432&classId=6"
                + "&sortField=1&sortOrder=desc&index=0&pageSize=50";
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "{\"data\":[{\"id\":7,\"name\":\"Mirrored\",\"downloadCount\":2}]}";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("download.modSource", "mirrorFirst");
            var provider = new CurseForgeProvider(fake, "key-1", settings);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None);

            Assert.Equal("Mirrored", Assert.Single(hits).Name);
            Assert.Equal(mirrorUrl, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task BadMirrorJsonFallsBackToOfficial()
        {
            string officialUrl = "https://api.curseforge.com/v1/mods/search?gameId=432&classId=6"
                + "&sortField=1&sortOrder=desc&index=0&pageSize=50";
            string mirrorUrl = "https://mod.mcimirror.top/curseforge/v1/mods/search?gameId=432&classId=6"
                + "&sortField=1&sortOrder=desc&index=0&pageSize=50";
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "not json";
            fake.Texts[officialUrl] = "{\"data\":[{\"id\":8,\"name\":\"Official\"}]}";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("download.modSource", "mirrorFirst");
            var provider = new CurseForgeProvider(fake, "key-1", settings);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None);

            Assert.Equal("Official", Assert.Single(hits).Name);
            Assert.Equal(new[] { mirrorUrl, officialUrl }, fake.RequestedUrls);
        }

        [Fact]
        public async Task OfficialOnlyNeverRequestsContentMirror()
        {
            string officialUrl = "https://api.curseforge.com/v1/mods/search?gameId=432&classId=6"
                + "&sortField=1&sortOrder=desc&index=0&pageSize=50";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("download.modSource", "officialOnly");
            var fake = new FakeHttpClient();
            var provider = new CurseForgeProvider(fake, "key-1", settings);

            await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(
                () => provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None));
            Assert.Equal(officialUrl, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task MirrorFallbackRespectsSwitch()
        {
            var fake = new FakeHttpClient();
            var provider = new CurseForgeProvider(fake, string.Empty, () => false);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => provider.SearchAsync("sodium", null, ContentProjectType.Mod, 0, CancellationToken.None));
            Assert.Empty(fake.RequestedUrls);
        }

        [Fact]
        public async Task SearchParsesEpochAndIsoDates()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.curseforge.com/v1/mods/search?gameId=432&classId=6"
                + "&sortField=1&sortOrder=desc&index=50&pageSize=50"] =
                "{\"data\":[{\"id\":1,\"name\":\"Dated\",\"downloadCount\":1,"
                + "\"dateCreated\":1609459200,\"dateModified\":\"2024-01-02T03:04:05Z\"}]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod, 50, CancellationToken.None);

            SearchHit hit = Assert.Single(hits);
            Assert.Equal(new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc), hit.CreatedAtUtc.Value);
            Assert.Equal(new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc), hit.UpdatedAtUtc.Value);
            Assert.Contains("index=50", fake.RequestedUrls[0]);
        }

        [Fact]
        public async Task ListFilesTreatsErrorBodyAsSourceFailure()
        {
            string mirrorUrl = "https://mod.mcimirror.top/curseforge/v1/mods/1738031/files?pageSize=50";
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "{\"error\":\"Bad Request\",\"code\":400}";
            var provider = new CurseForgeProvider(fake, string.Empty, () => true);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => provider.ListFilesAsync("1738031", string.Empty, CancellationToken.None));

            Assert.Equal("这个内容源当前不可用", ex.Message);
        }

        [Fact]
        public async Task ListFilesReturnsEmptyForGenuineEmptyData()
        {
            string mirrorUrl = "https://mod.mcimirror.top/curseforge/v1/mods/1738031/files?pageSize=50&modLoaderType=4";
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "{\"data\":[],\"pagination\":{\"index\":0,\"pageSize\":50,\"resultCount\":0,\"totalCount\":0}}";
            var provider = new CurseForgeProvider(fake, string.Empty, () => true);

            List<ProjectFileEntry> files = await provider.ListFilesAsync(
                "1738031", string.Empty, MoonLauncher.Core.Game.VersionLoader.Fabric, CancellationToken.None);

            Assert.Empty(files);
        }

        [Fact]
        public async Task ListFilesPaginatesBeyondFirstPage()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.curseforge.com/v1/mods/42/files?pageSize=50"] =
                "{\"data\":[{\"id\":1,\"fileName\":\"first.jar\",\"downloadUrl\":\"https://cf/1.jar\"}],\"pagination\":{\"index\":0,\"pageSize\":50,\"resultCount\":1,\"totalCount\":2}}";
            fake.Texts["https://api.curseforge.com/v1/mods/42/files?pageSize=50&index=1"] =
                "{\"data\":[{\"id\":2,\"fileName\":\"second.jar\",\"downloadUrl\":\"https://cf/2.jar\"}],\"pagination\":{\"index\":1,\"pageSize\":50,\"resultCount\":1,\"totalCount\":2}}";
            var provider = new CurseForgeProvider(fake, "key-1");

            List<ProjectFileEntry> files = await provider.ListFilesAsync("42", string.Empty, CancellationToken.None);

            Assert.Equal(2, files.Count);
            Assert.Equal("first.jar", files[0].FileName);
            Assert.Equal("second.jar", files[1].FileName);
        }

        [Fact]
        public async Task OptiFineFilterUsesOnlyStructuredTags()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.curseforge.com/v1/mods/search?gameId=432&classId=6&sortField=1&sortOrder=desc&index=0&pageSize=50&searchFilter=cape"] =
                "{\"data\":["
                + "{\"id\":1,\"name\":\"Cape Tweaks\",\"summary\":\"Cosmetics\",\"latestFiles\":[{\"fileName\":\"capes.jar\",\"gameVersions\":[\"1.20.1\",\"OptiFine\"]}]},"
                + "{\"id\":2,\"name\":\"OptiFine Forge\",\"summary\":\"Forge mod\",\"latestFiles\":[{\"fileName\":\"forge.jar\",\"gameVersions\":[\"1.20.1\",\"Forge\"]}]},"
                + "{\"id\":3,\"name\":\"Iris\",\"summary\":\"OptiFine replacement\",\"categories\":[{\"slug\":\"optifine\"}],\"latestFiles\":[{\"fileName\":\"iris.jar\",\"gameVersions\":[\"1.20.1\",\"Fabric\"]}]}"
                + "]}";
            fake.Texts["https://api.curseforge.com/v1/mods/1/files?pageSize=50"] =
                "{\"data\":["
                + "{\"id\":10,\"fileName\":\"capes.jar\",\"gameVersions\":[\"1.20.1\",\"OptiFine\"]},"
                + "{\"id\":11,\"fileName\":\"optifine-forge.jar\",\"gameVersions\":[\"1.20.1\",\"Forge\"]}"
                + "]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            List<SearchHit> hits = await provider.SearchAsync("cape", string.Empty, ContentProjectType.Mod, MoonLauncher.Core.Game.VersionLoader.OptiFine, 0, CancellationToken.None);
            Assert.Single(hits);
            Assert.Equal("1", hits[0].ProjectId);

            List<ProjectFileEntry> files = await provider.ListFilesAsync("1", string.Empty, MoonLauncher.Core.Game.VersionLoader.OptiFine, CancellationToken.None);
            Assert.Single(files);
            Assert.Equal("capes.jar", files[0].FileName);
            Assert.Equal(new[] { "OptiFine" }, files[0].Loaders);
        }

        [Fact]
        public async Task SearchRejectsErrorBodyAndHandlesOutOfRangeEpochAndSnapshotVersions()
        {
            var errorFake = new FakeHttpClient();
            errorFake.Texts["https://api.curseforge.com/v1/mods/search?gameId=432&classId=6&sortField=1&sortOrder=desc&index=0&pageSize=50"] =
                "{\"error\":\"rate limited\"}";
            var errorProvider = new CurseForgeProvider(errorFake, "key-1");
            await Assert.ThrowsAsync<FormatException>(() => errorProvider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None));

            var fake = new FakeHttpClient();
            fake.Texts["https://api.curseforge.com/v1/mods/search?gameId=432&classId=6&sortField=1&sortOrder=desc&index=0&pageSize=50"] =
                "{\"data\":[{\"id\":1,\"name\":\"WildDate\",\"dateCreated\":99999999999999999}]}";
            fake.Texts["https://api.curseforge.com/v1/mods/1/files?pageSize=50"] =
                "{\"data\":[{\"id\":10,\"fileName\":\"snap.jar\",\"gameVersions\":[\"24w14a\",\"Fabric\"]}]}";
            var provider = new CurseForgeProvider(fake, "key-1");

            SearchHit hit = Assert.Single(await provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None));
            Assert.Equal(DateTime.MinValue, hit.CreatedAtUtc.Value);

            ProjectFileEntry file = Assert.Single(await provider.ListFilesAsync("1", string.Empty, CancellationToken.None));
            Assert.Contains("24w14a", file.GameVersions);
        }

        [Fact]
        public async Task OptiFineFilteredPageKeepsRawPagination()
        {
            var fake = new FakeHttpClient();
            var mods = new List<string>();
            for (int i = 0; i < 50; i++)
            {
                string loader = i == 0 ? "OptiFine" : "Forge";
                mods.Add("{\"id\":" + (i + 1) + ",\"name\":\"Mod " + i + "\",\"latestFiles\":[{\"fileName\":\"mod.jar\",\"gameVersions\":[\"" + loader + "\"]}]}");
            }

            fake.Texts["https://api.curseforge.com/v1/mods/search?gameId=432&classId=6&sortField=1&sortOrder=desc&index=0&pageSize=50"] =
                "{\"data\":[" + string.Join(",", mods) + "],\"pagination\":{\"index\":0,\"resultCount\":50,\"totalCount\":51}}";
            var provider = new CurseForgeProvider(fake, "key-1");

            ContentSearchPage page = await provider.SearchPageAsync(null, null, ContentProjectType.Mod,
                MoonLauncher.Core.Game.VersionLoader.OptiFine, null, 0, CancellationToken.None);

            Assert.Single(page.Hits);
            Assert.True(page.HasMore);
        }

        [Fact]
        public async Task ListFilesFetchesRemainingPagesConcurrentlyInOrder()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.curseforge.com/v1/mods/77/files?pageSize=50"] =
                "{\"data\":[{\"id\":1,\"fileName\":\"p1.jar\",\"downloadUrl\":\"https://cf/1.jar\"}],\"pagination\":{\"index\":0,\"pageSize\":50,\"resultCount\":1,\"totalCount\":3}}";
            fake.Texts["https://api.curseforge.com/v1/mods/77/files?pageSize=50&index=1"] =
                "{\"data\":[{\"id\":2,\"fileName\":\"p2.jar\",\"downloadUrl\":\"https://cf/2.jar\"}],\"pagination\":{\"index\":1,\"pageSize\":50,\"resultCount\":1,\"totalCount\":3}}";
            fake.Texts["https://api.curseforge.com/v1/mods/77/files?pageSize=50&index=2"] =
                "{\"data\":[{\"id\":3,\"fileName\":\"p3.jar\",\"downloadUrl\":\"https://cf/3.jar\"}],\"pagination\":{\"index\":2,\"pageSize\":50,\"resultCount\":1,\"totalCount\":3}}";
            var provider = new CurseForgeProvider(fake, "key-1");

            List<ProjectFileEntry> files = await provider.ListFilesAsync("77", string.Empty, CancellationToken.None);

            Assert.Equal(3, files.Count);
            Assert.Equal("p1.jar", files[0].FileName);
            Assert.Equal("p2.jar", files[1].FileName);
            Assert.Equal("p3.jar", files[2].FileName);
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
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { return _inner.GetJsonAsync(url, cancellationToken); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                Keys.Add(headers["x-api-key"]);
                return _inner.GetJsonAsync(url, headers, cancellationToken);
            }
            public Task<string> GetStringAsync(string url) { return _inner.GetStringAsync(url); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { return _inner.GetStringAsync(url, cancellationToken); }
            public Task<byte[]> GetBytesAsync(string url) { return _inner.GetBytesAsync(url); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { return _inner.GetBytesAsync(url, cancellationToken); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { return _inner.DownloadFileAsync(url, path, progress, cancellationToken); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { return _inner.PostJsonAsync(url, body, headers); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { return _inner.PostJsonAsync(url, body, headers, cancellationToken); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { return _inner.PostFormAsync(url, form, headers); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { return _inner.PostFormAsync(url, form, headers, cancellationToken); }
            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken) { return _inner.OpenRangeStreamAsync(url, from, to, cancellationToken); }
        }
    }
}
