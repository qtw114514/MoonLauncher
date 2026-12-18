using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ModrinthProviderTests
    {
        [Fact]
        public async Task SearchParsesHits()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"],[\"versions:1.20.1\"]]");
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=sodium&facets=" + facets] =
                "{\"hits\":[{\"project_id\":\"AABBCC\",\"slug\":\"sodium\",\"title\":\"Sodium\","
                + "\"description\":\"A rendering optimization mod\",\"author\":\"jellysquid\","
                + "\"downloads\":1000000,\"icon_url\":\"https://cdn.test/icon.png\","
                + "\"versions\":[\"1.20.1\",\"1.20\"]}],\"total_hits\":1}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, 0, CancellationToken.None);

            var hit = Assert.Single(hits);
            Assert.Equal(ContentSource.Modrinth, hit.Source);
            Assert.Equal("AABBCC", hit.ProjectId);
            Assert.Equal("Sodium", hit.Name);
            Assert.Equal("jellysquid", hit.Author);
            Assert.Equal(1000000, hit.Downloads);
            Assert.Equal("https://cdn.test/icon.png", hit.IconUrl);
            Assert.Equal(new[] { "1.20.1", "1.20" }, hit.GameVersions);
        }


        [Fact]
        public async Task SearchParsesLoaderCategory()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"],[\"versions:1.20.1\"]]");
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=sodium&facets=" + facets] =
                "{\"hits\":[{\"project_id\":\"AABBCC\",\"title\":\"Sodium\",\"author\":\"jellysquid\","
                + "\"description\":\"render\",\"downloads\":10,\"versions\":[\"1.20.1\"],"
                + "\"categories\":[\"fabric\",\"optimization\"]}],\"total_hits\":1}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, 0, CancellationToken.None);

            Assert.Equal("Fabric", Assert.Single(hits).LoaderLabel);
        }

        [Fact]
        public async Task CategoryFilterMapsSlugAndParsesNormalizedCategories()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"],[\"categories:vanilla-like\"]]");
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=&facets=" + facets] =
                "{\"hits\":[{\"project_id\":\"P1\",\"title\":\"Pack\",\"categories\":[\"optimization\",\"vanilla-like\",\"fabric\"],"
                + "\"display_categories\":[\"optimization\"],\"versions\":[\"1.20.1\"]}],\"total_hits\":1}";
            fake.Texts["https://api.modrinth.com/v2/project/P1"] =
                "{\"id\":\"P1\",\"slug\":\"pack\",\"title\":\"Pack\",\"project_type\":\"mod\",\"categories\":[\"magic\",\"library\"]}";
            var provider = new ModrinthProvider(fake);

            ContentSearchPage page = await provider.SearchPageAsync(string.Empty, null, ContentProjectType.Mod, VersionLoader.Vanilla, null, "vanilla", 0, CancellationToken.None);
            ProjectDetails details = await provider.GetDetailsAsync("P1", CancellationToken.None);

            SearchHit hit = Assert.Single(page.Hits);
            Assert.Equal(new[] { "optimization", "vanilla", "fabric" }, hit.Categories);
            Assert.Equal(new[] { "magic", "library" }, details.Categories);
        }

        [Fact]
        public async Task SearchWithoutGameVersionOmitsVersionFacet()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=&facets="
                + Uri.EscapeDataString("[[\"project_type:modpack\"]]")] = "{\"hits\":[]}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Modpack, 0, CancellationToken.None);

            Assert.Empty(hits);
        }

        [Fact]
        public async Task DetailsBuildsWebUrlAndBody()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/project/AABBCC"] =
                "{\"id\":\"AABBCC\",\"slug\":\"sodium\",\"title\":\"Sodium\",\"description\":\"short\","
                + "\"body\":\"long body\",\"project_type\":\"mod\",\"downloads\":5,"
                + "\"game_versions\":[\"1.20.1\"]}";
            var provider = new ModrinthProvider(fake);

            ProjectDetails details = await provider.GetDetailsAsync("AABBCC", CancellationToken.None);

            Assert.Equal("AABBCC", details.ProjectId);
            Assert.Equal("long body", details.Body);
            Assert.Equal("https://modrinth.com/mod/sodium", details.WebUrl);
            Assert.Equal(new[] { "1.20.1" }, details.GameVersions);
        }

        [Fact]
        public async Task FilesPicksPrimaryFile()
        {
            var fake = new FakeHttpClient();
            string url = "https://api.modrinth.com/v2/project/AABBCC/version?game_versions="
                + Uri.EscapeDataString("[\"1.20.1\"]");
            fake.Texts[url] =
                "[{\"id\":\"v1\",\"name\":\"Sodium 0.5.0\",\"version_number\":\"0.5.0\","
                + "\"game_versions\":[\"1.20.1\"],\"version_type\":\"release\","
                + "\"date_published\":\"2024-03-04T05:06:07Z\","
                + "\"files\":[{\"filename\":\"sodium.jar\",\"url\":\"https://cdn.test/sodium.jar\","
                + "\"size\":42,\"primary\":false,\"hashes\":{\"sha1\":\"abc\"}},"
                + "{\"filename\":\"sodium-main.jar\",\"url\":\"https://cdn.test/sodium-main.jar\","
                + "\"size\":43,\"primary\":true,\"hashes\":{\"sha1\":\"def\"}}]}]";
            var provider = new ModrinthProvider(fake);

            var files = await provider.ListFilesAsync("AABBCC", "1.20.1", CancellationToken.None);

            ProjectFileEntry entry = Assert.Single(files);
            Assert.Equal("v1", entry.FileId);
            Assert.Equal("sodium-main.jar", entry.FileName);
            Assert.Equal("https://cdn.test/sodium-main.jar", entry.Url);
            Assert.Equal("def", entry.Sha1);
            Assert.Equal(43, entry.Size);
            Assert.Equal("release", entry.ReleaseType);
            Assert.Equal(new DateTimeOffset(2024, 3, 4, 5, 6, 7, TimeSpan.Zero), entry.PublishTime);
        }

        [Fact]
        public async Task LoaderFiltersSearchAndFiles()
        {
            var fake = new FakeHttpClient();
            string searchFacets = Uri.EscapeDataString("[[\"project_type:mod\"],[\"versions:1.20.1\"],[\"categories:fabric\"]]");
            fake.Texts["https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=sodium&facets=" + searchFacets] = "{\"hits\":[]}";
            string fileUrl = "https://api.modrinth.com/v2/project/AABBCC/version?game_versions="
                + Uri.EscapeDataString("[\"1.20.1\"]")
                + "&loaders=" + Uri.EscapeDataString("[\"fabric\"]");
            fake.Texts[fileUrl] = "[{\"id\":\"v1\",\"loaders\":[\"fabric\"],\"files\":[{\"filename\":\"sodium.jar\",\"url\":\"https://cdn.test/sodium.jar\",\"size\":1}]}]";
            var provider = new ModrinthProvider(fake);

            Assert.Empty(await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, MoonLauncher.Core.Game.VersionLoader.Fabric, 0, CancellationToken.None));
            ProjectFileEntry file = Assert.Single(await provider.ListFilesAsync("AABBCC", "1.20.1", MoonLauncher.Core.Game.VersionLoader.Fabric, CancellationToken.None));

            Assert.Equal(new[] { "fabric" }, file.Loaders);
        }

        [Fact]
        public async Task SearchPassesOffsetToApi()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"]]");
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/search?limit=50&offset=50&index=relevance&query=&facets=" + facets] =
                "{\"hits\":[]}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod, 50, CancellationToken.None);

            Assert.Empty(hits);
            Assert.Equal(
                "https://api.modrinth.com/v2/search?limit=50&offset=50&index=relevance&query=&facets=" + facets,
                Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task SearchPageUsesRawHitCountAndTotalHits()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"]]");
            var fake = new FakeHttpClient();
            var hits = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 50; i++)
            {
                hits.Add("{\"project_id\":\"p" + i + "\",\"title\":\"Mod " + i + "\"}");
            }

            fake.Texts["https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=&facets=" + facets] =
                "{\"hits\":[" + string.Join(",", hits) + "],\"total_hits\":51}";
            var provider = new ModrinthProvider(fake);

            ContentSearchPage page = await provider.SearchPageAsync(null, null, ContentProjectType.Mod,
                MoonLauncher.Core.Game.VersionLoader.Vanilla, null, 0, CancellationToken.None);

            Assert.Equal(50, page.Hits.Count);
            Assert.True(page.HasMore);
        }

        [Fact]
        public async Task SearchPassesSortToIndexParam()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"]]");
            var fake = new FakeHttpClient();
            string url = "https://api.modrinth.com/v2/search?limit=50&offset=0&index=downloads&query=&facets=" + facets;
            fake.Texts[url] = "{\"hits\":[]}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod,
                MoonLauncher.Core.Game.VersionLoader.Vanilla, ContentSortOrder.Downloads, 0, CancellationToken.None);

            Assert.Empty(hits);
            Assert.Equal(url, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task LookupBySha1ReturnsVersionMap()
        {
            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.modrinth.com/v2/version_files"] =
                JNode.Parse("{\"aa\":{\"project_id\":\"p1\"},\"bb\":{\"project_id\":\"p2\"}}");
            var provider = new ModrinthProvider(fake);

            var map = await provider.LookupFilesBySha1Async(new[] { "AA", "bb", null }, CancellationToken.None);

            Assert.Equal(2, map.Count);
            Assert.Equal("p1", map["aa"]["project_id"].AsString());
            Assert.Single(fake.PostedBodies);
            Assert.Equal("sha1", fake.PostedBodies[0]["algorithm"].AsString());
        }

        [Fact]
        public async Task MirrorEnabledUsesMirrorBeforeOfficial()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"]]");
            string mirrorUrl = "https://mod.mcimirror.top/modrinth/v2/search?limit=50&offset=0&index=relevance&query=&facets=" + facets;
            var fake = new FakeHttpClient();
            // 官方源无路由必然失败；镜像有数据
            fake.Texts[mirrorUrl] = "{\"hits\":[{\"project_id\":\"AABBCC\",\"title\":\"Sodium\",\"downloads\":1}]}";
            var provider = new ModrinthProvider(fake, () => true);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None);

            Assert.Equal("AABBCC", Assert.Single(hits).ProjectId);
            Assert.Equal(mirrorUrl, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task BadMirrorJsonFallsBackToOfficial()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"]]");
            string officialUrl = "https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=&facets=" + facets;
            string mirrorUrl = "https://mod.mcimirror.top/modrinth/v2/search?limit=50&offset=0&index=relevance&query=&facets=" + facets;
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "not json";
            fake.Texts[officialUrl] = "{\"hits\":[{\"project_id\":\"OFFICIAL\",\"title\":\"Official\"}]}";
            var provider = new ModrinthProvider(fake, () => true);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None);

            Assert.Equal("OFFICIAL", Assert.Single(hits).ProjectId);
            Assert.Equal(new[] { mirrorUrl, officialUrl }, fake.RequestedUrls);
        }

        [Fact]
        public async Task OfficialOnlyNeverRequestsContentMirror()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"]]");
            string officialUrl = "https://api.modrinth.com/v2/search?limit=50&offset=0&index=relevance&query=&facets=" + facets;
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("download.modSource", "officialOnly");
            var fake = new FakeHttpClient();
            fake.Texts[officialUrl] = "{\"hits\":[]}";
            var provider = new ModrinthProvider(fake, settings);

            Assert.Empty(await provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None));
            Assert.Equal(officialUrl, Assert.Single(fake.RequestedUrls));
        }

        [Fact]
        public async Task MirrorFallbackRespectsSwitch()
        {
            var fake = new FakeHttpClient();
            var provider = new ModrinthProvider(fake, () => false);

            await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(
                () => provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None));

            Assert.Single(fake.RequestedUrls);
            Assert.StartsWith("https://api.modrinth.com/", fake.RequestedUrls[0]);
        }

        [Fact]
        public async Task SearchTreatsErrorBodyAsSourceFailure()
        {
            string facets = Uri.EscapeDataString("[[\"project_type:mod\"]]");
            string mirrorUrl = "https://mod.mcimirror.top/modrinth/v2/search?limit=50&offset=0&index=relevance&query=&facets=" + facets;
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "{\"error\":\"bad gateway\"}";
            var provider = new ModrinthProvider(fake, () => true);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => provider.SearchAsync(null, null, ContentProjectType.Mod, 0, CancellationToken.None));

            Assert.Equal("这个内容源当前不可用", ex.Message);
        }

        [Fact]
        public async Task ListFilesTreatsErrorBodyAsSourceFailure()
        {
            string mirrorUrl = "https://mod.mcimirror.top/modrinth/v2/project/AABBCC/version";
            var fake = new FakeHttpClient();
            fake.Texts[mirrorUrl] = "{\"error\":\"bad gateway\"}";
            var provider = new ModrinthProvider(fake, () => true);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => provider.ListFilesAsync("AABBCC", string.Empty, CancellationToken.None));

            Assert.Equal("这个内容源当前不可用", ex.Message);
        }

        [Fact]
        public async Task ListFilesSkipsEntriesWithMissingFileName()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/project/AABBCC/version"] =
                "[{\"id\":\"v1\",\"name\":\"Broken\",\"files\":[{\"url\":\"https://cdn.example/a.jar\"}]},"
                + "{\"id\":\"v2\",\"name\":\"Good\",\"files\":[{\"url\":\"https://cdn.example/b.jar\",\"filename\":\"b.jar\"}]}]";
            var provider = new ModrinthProvider(fake);

            var files = await provider.ListFilesAsync("AABBCC", string.Empty, CancellationToken.None);

            ProjectFileEntry only = Assert.Single(files);
            Assert.Equal("b.jar", only.FileName);
        }
    }
}
