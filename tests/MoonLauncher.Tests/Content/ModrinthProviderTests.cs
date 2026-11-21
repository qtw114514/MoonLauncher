using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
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
            fake.Texts["https://api.modrinth.com/v2/search?limit=20&query=sodium&facets=" + facets] =
                "{\"hits\":[{\"project_id\":\"AABBCC\",\"slug\":\"sodium\",\"title\":\"Sodium\","
                + "\"description\":\"A rendering optimization mod\",\"author\":\"jellysquid\","
                + "\"downloads\":1000000,\"icon_url\":\"https://cdn.test/icon.png\","
                + "\"versions\":[\"1.20.1\",\"1.20\"]}],\"total_hits\":1}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, CancellationToken.None);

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
            fake.Texts["https://api.modrinth.com/v2/search?limit=20&query=sodium&facets=" + facets] =
                "{\"hits\":[{\"project_id\":\"AABBCC\",\"title\":\"Sodium\",\"author\":\"jellysquid\","
                + "\"description\":\"render\",\"downloads\":10,\"versions\":[\"1.20.1\"],"
                + "\"categories\":[\"fabric\",\"optimization\"]}],\"total_hits\":1}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, CancellationToken.None);

            Assert.Equal("Fabric", Assert.Single(hits).LoaderLabel);
        }

        [Fact]
        public async Task SearchWithoutGameVersionOmitsVersionFacet()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://api.modrinth.com/v2/search?limit=20&query=&facets="
                + Uri.EscapeDataString("[[\"project_type:modpack\"]]")] = "{\"hits\":[]}";
            var provider = new ModrinthProvider(fake);

            var hits = await provider.SearchAsync(null, null, ContentProjectType.Modpack, CancellationToken.None);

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
        }

        [Fact]
        public async Task LoaderFiltersSearchAndFiles()
        {
            var fake = new FakeHttpClient();
            string searchFacets = Uri.EscapeDataString("[[\"project_type:mod\"],[\"versions:1.20.1\"],[\"categories:fabric\"]]");
            fake.Texts["https://api.modrinth.com/v2/search?limit=20&query=sodium&facets=" + searchFacets] = "{\"hits\":[]}";
            string fileUrl = "https://api.modrinth.com/v2/project/AABBCC/version?game_versions="
                + Uri.EscapeDataString("[\"1.20.1\"]")
                + "&loaders=" + Uri.EscapeDataString("[\"fabric\"]");
            fake.Texts[fileUrl] = "[{\"id\":\"v1\",\"loaders\":[\"fabric\"],\"files\":[{\"filename\":\"sodium.jar\",\"url\":\"https://cdn.test/sodium.jar\",\"size\":1}]}]";
            var provider = new ModrinthProvider(fake);

            Assert.Empty(await provider.SearchAsync("sodium", "1.20.1", ContentProjectType.Mod, MoonLauncher.Core.Game.VersionLoader.Fabric, CancellationToken.None));
            ProjectFileEntry file = Assert.Single(await provider.ListFilesAsync("AABBCC", "1.20.1", MoonLauncher.Core.Game.VersionLoader.Fabric, CancellationToken.None));

            Assert.Equal(new[] { "fabric" }, file.Loaders);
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
    }
}
