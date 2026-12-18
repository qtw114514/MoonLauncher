using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Content
{
    // Modrinth API v2，文档 https://docs.modrinth.com/api/
    // Modrinth 要求 User-Agent 携带项目名，NetHttpClient 的默认 UA 已满足
    // 官方源请求失败时按 mirrors.mcim 开关回退 MCIM 镜像（与 CurseForgeProvider 同款）
    public sealed class ModrinthProvider : IContentProvider
    {
        public const string ApiBase = "https://api.modrinth.com/v2";

        // MCIM 按 /<源>/<原 API 路径> 镜像 Modrinth
        public const string MirrorBase = "https://mod.mcimirror.top/modrinth/v2";

        private const int SearchLimit = 50;

        private readonly IHttpClient _http;
        private readonly Func<bool> _mirrorEnabled;
        private readonly MoonLauncher.Core.Settings.Settings _settings;

        public ModrinthProvider(IHttpClient http, Func<bool> mirrorEnabled = null)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
            _mirrorEnabled = mirrorEnabled;
            var netHttp = http as NetHttpClient;
            _settings = netHttp == null ? null : netHttp.Settings;
        }

        public ModrinthProvider(IHttpClient http, MoonLauncher.Core.Settings.Settings settings)
            : this(http, () => settings != null && settings.GetBool("mirrors.mcim", true))
        {
            _settings = settings;
        }

        public ContentSource Source
        {
            get { return ContentSource.Modrinth; }
        }

        public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, int offset, CancellationToken cancellationToken)
        {
            return SearchAsync(query, mcVersion, type, VersionLoader.Vanilla, offset, cancellationToken);
        }

        public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, int offset, CancellationToken cancellationToken)
        {
            return SearchAsync(query, mcVersion, type, loader, null, offset, cancellationToken);
        }

        public async Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken)
        {
            ContentSearchPage page = await SearchPageAsync(query, mcVersion, type, loader, sort, offset, cancellationToken).ConfigureAwait(false);
            return page.Hits;
        }

        public Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken)
        {
            return SearchPageAsync(query, mcVersion, type, loader, sort, null, offset, cancellationToken);
        }

        public async Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, string category, int offset, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var facetGroups = new List<string>();
            facetGroups.Add("[\"project_type:" + TypeSlug(type) + "\"]");
            if (!string.IsNullOrWhiteSpace(mcVersion))
            {
                facetGroups.Add("[\"versions:" + mcVersion.Trim() + "\"]");
            }

            string loaderName = LoaderSlug(loader);
            if (loaderName != null)
            {
                facetGroups.Add("[\"categories:" + loaderName + "\"]");
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                string categorySlug = ContentCategories.ToModrinthSlug(category.Trim());
                facetGroups.Add("[\"categories:" + categorySlug + "\"]");
            }

            string facets = "[" + string.Join(",", facetGroups) + "]";
            string path = "/search?limit=" + SearchLimit
                + "&offset=" + Math.Max(0, offset)
                + "&index=" + SortIndex(sort)
                + "&query=" + Uri.EscapeDataString(query ?? string.Empty)
                + "&facets=" + Uri.EscapeDataString(facets);
            JNode json = await GetJsonWithFallbackAsync(path, cancellationToken).ConfigureAwait(false);

            JNode list = json == null ? null : json["hits"];
            // 镜像降级可能返回错误结构；这与「真的没有结果」必须区分
            if (list == null || list.Type != JNodeType.Array)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            var hits = new List<SearchHit>();
            for (int i = 0; i < list.Count; i++)
            {
                hits.Add(ParseHit(list.Get(i)));
            }

            bool hasMore = list.Count >= SearchLimit;
            if (json["total_hits"] != null)
            {
                int totalHits = JsonFields.Int(json, "total_hits", 0);
                hasMore = Math.Max(0, offset) + list.Count < totalHits;
            }

            return new ContentSearchPage { Hits = hits, HasMore = hasMore };
        }

        public async Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(projectId))
            {
                throw new ArgumentNullException("projectId");
            }

            cancellationToken.ThrowIfCancellationRequested();
            JNode json = await GetJsonWithFallbackAsync("/project/" + Uri.EscapeDataString(projectId), cancellationToken).ConfigureAwait(false);
            if (json == null || json.Type != JNodeType.Object)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            string typeSlug = JsonFields.String(json, "project_type") ?? "mod";
            string slug = JsonFields.String(json, "slug") ?? JsonFields.String(json, "id");
            var details = new ProjectDetails
            {
                Source = ContentSource.Modrinth,
                ProjectId = JsonFields.String(json, "id"),
                Name = JsonFields.String(json, "title"),
                Description = JsonFields.String(json, "description"),
                Body = JsonFields.String(json, "body"),
                Downloads = JsonFields.Long(json, "downloads", 0),
                IconUrl = JsonFields.String(json, "icon_url"),
                UpdatedAtUtc = ParseTime(JsonFields.String(json, "updated")),
                CreatedAtUtc = ParseTime(JsonFields.String(json, "published")),
                WebUrl = "https://modrinth.com/" + typeSlug + "/" + slug,
            };
            AppendStrings(details.GameVersions, json["game_versions"]);
            AppendModrinthCategories(details.Categories, json["categories"]);
            return details;
        }

        // mcVersion 为空返回全部文件；Modrinth 接口本身按发布从新到旧排序
        public Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, CancellationToken cancellationToken)
        {
            return ListFilesAsync(projectId, mcVersion, VersionLoader.Vanilla, cancellationToken);
        }

        public async Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, VersionLoader loader, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(projectId))
            {
                throw new ArgumentNullException("projectId");
            }

            cancellationToken.ThrowIfCancellationRequested();
            string path = "/project/" + Uri.EscapeDataString(projectId) + "/version";
            var query = new List<string>();
            if (!string.IsNullOrWhiteSpace(mcVersion))
            {
                query.Add("game_versions=" + Uri.EscapeDataString("[\"" + mcVersion.Trim() + "\"]"));
            }

            string loaderName = LoaderSlug(loader);
            if (loaderName != null)
            {
                query.Add("loaders=" + Uri.EscapeDataString("[\"" + loaderName + "\"]"));
            }

            if (query.Count > 0)
            {
                path += "?" + string.Join("&", query);
            }

            JNode json = await GetJsonWithFallbackAsync(path, cancellationToken).ConfigureAwait(false);
            // 合法的空结果是空数组；非数组是源故障，不能吞成「没有文件」
            if (json == null || json.Type != JNodeType.Array)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            var files = new List<ProjectFileEntry>();
            for (int i = 0; i < json.Count; i++)
            {
                ProjectFileEntry entry = ParseVersion(json.Get(i));
                if (entry != null)
                {
                    files.Add(entry);
                }
            }

            return files;
        }

        // sha1 对应的 version JSON；查不到的哈希不出现在结果里。导出整合包用
        public async Task<Dictionary<string, JNode>> LookupFilesBySha1Async(IEnumerable<string> sha1s, CancellationToken cancellationToken)
        {
            var result = new Dictionary<string, JNode>(StringComparer.OrdinalIgnoreCase);
            var batch = new List<string>();
            foreach (string sha1 in sha1s)
            {
                if (!string.IsNullOrEmpty(sha1))
                {
                    batch.Add(sha1.ToLowerInvariant());
                }
            }

            for (int offset = 0; offset < batch.Count; offset += 500)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(500, batch.Count - offset);
                var hashes = JNode.CreateArray();
                for (int i = 0; i < count; i++)
                {
                    hashes.Add(JNode.CreateString(batch[offset + i]));
                }

                var body = JNode.CreateObject();
                body["hashes"] = hashes;
                body["algorithm"] = JNode.CreateString("sha1");
                JNode json = await PostJsonWithFallbackAsync("/version_files", body, cancellationToken).ConfigureAwait(false);
                if (json != null && json.Type == JNodeType.Object)
                {
                    foreach (var pair in json.Properties())
                    {
                        result[pair.Key] = pair.Value;
                    }
                }
            }

            return result;
        }

        private Task<JNode> GetJsonWithFallbackAsync(string path, CancellationToken cancellationToken)
        {
            return SourceRacer.GetJsonAsync(_http, CandidateUrls(path), null, cancellationToken);
        }

        private async Task<JNode> PostJsonWithFallbackAsync(string path, JNode body, CancellationToken cancellationToken)
        {
            Exception lastError = null;
            foreach (string url in MirrorRules.OrderByHealth(CandidateUrls(path)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    JNode result = await _http.PostJsonAsync(url, body, null, cancellationToken).ConfigureAwait(false);
                    MirrorRules.ReportSuccess(url);
                    return result;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    MirrorRules.ReportFailure(url);
                    lastError = ex;
                }
            }

            throw lastError;
        }

        private IList<string> CandidateUrls(string path)
        {
            var urls = new List<string>();
            if (!MirrorEnabled())
            {
                urls.Add(ApiBase + path);
                return urls;
            }

            bool officialFirst = _settings != null && string.Equals(
                _settings.GetString("download.modSource", MirrorRules.ModeMirrorFirst),
                MirrorRules.ModeOfficialFirst,
                StringComparison.OrdinalIgnoreCase);
            if (officialFirst)
            {
                urls.Add(ApiBase + path);
                urls.Add(MirrorBase + path);
            }
            else
            {
                urls.Add(MirrorBase + path);
                urls.Add(ApiBase + path);
            }

            return urls;
        }

        private bool MirrorEnabled()
        {
            bool officialOnly = _settings != null && string.Equals(
                _settings.GetString("download.modSource", MirrorRules.ModeMirrorFirst),
                MirrorRules.ModeOfficialOnly,
                StringComparison.OrdinalIgnoreCase);
            return !officialOnly && _mirrorEnabled != null && _mirrorEnabled();
        }

        internal static string TypeSlug(ContentProjectType type)
        {
            switch (type)
            {
                case ContentProjectType.Modpack:
                    return "modpack";
                case ContentProjectType.ResourcePack:
                    return "resourcepack";
                case ContentProjectType.DataPack:
                    return "datapack";
                case ContentProjectType.Shader:
                    return "shader";
                default:
                    return "mod";
            }
        }

        // Modrinth 搜索的 index 参数；未知排序回退相关度
        internal static string SortIndex(string sort)
        {
            switch (sort)
            {
                case ContentSortOrder.Downloads:
                    return "downloads";
                case ContentSortOrder.Updated:
                    return "updated";
                case ContentSortOrder.Newest:
                    return "newest";
                default:
                    return "relevance";
            }
        }

        internal static string LoaderSlug(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge:
                    return "forge";
                case VersionLoader.NeoForge:
                    return "neoforge";
                case VersionLoader.Fabric:
                    return "fabric";
                case VersionLoader.Quilt:
                    return "quilt";
                case VersionLoader.OptiFine:
                    return "optifine";
                default:
                    return null;
            }
        }

        private static SearchHit ParseHit(JNode hit)
        {
            var result = new SearchHit
            {
                Source = ContentSource.Modrinth,
                ProjectId = JsonFields.String(hit, "project_id"),
                Name = JsonFields.String(hit, "title"),
                Author = JsonFields.String(hit, "author"),
                Description = JsonFields.String(hit, "description"),
                Downloads = JsonFields.Long(hit, "downloads", 0),
                IconUrl = JsonFields.String(hit, "icon_url"),
                UpdatedAtUtc = ParseTime(JsonFields.String(hit, "date_modified")),
                CreatedAtUtc = ParseTime(JsonFields.String(hit, "date_created")),
            };
            result.LoaderLabel = ParseLoaderLabel(hit["categories"]);
            AppendModrinthCategories(result.Categories, hit["categories"]);
            AppendModrinthCategories(result.Categories, hit["display_categories"]);
            AppendStrings(result.GameVersions, hit["versions"]);
            return result;
        }

        private static void AppendModrinthCategories(List<string> target, JNode categories)
        {
            if (categories == null || categories.Type != JNodeType.Array)
            {
                return;
            }

            for (int i = 0; i < categories.Count; i++)
            {
                JNode item = categories.Get(i);
                string category = ContentCategories.NormalizeModrinth(item == null ? null : item.AsString());
                ContentCategories.AddDistinct(target, category);
            }
        }

        private static string ParseLoaderLabel(JNode categories)
        {
            if (categories == null || categories.Type != JNodeType.Array)
            {
                return string.Empty;
            }

            for (int i = 0; i < categories.Count; i++)
            {
                string value = categories.Get(i) == null ? string.Empty : categories.Get(i).AsString();
                switch (value)
                {
                    case "fabric":
                        return L.Versions.LoaderFabric;
                    case "forge":
                        return L.Versions.LoaderForge;
                    case "neoforge":
                        return L.Versions.LoaderNeoForge;
                    case "quilt":
                        return L.Versions.LoaderQuilt;
                    case "optifine":
                        return L.Versions.LoaderOptiFine;
                }
            }

            return string.Empty;
        }

        private static ProjectFileEntry ParseVersion(JNode version)
        {
            JNode files = version == null ? null : version["files"];
            if (files == null || files.Type != JNodeType.Array || files.Count == 0)
            {
                return null;
            }

            JNode picked = null;
            for (int i = 0; i < files.Count; i++)
            {
                JNode file = files.Get(i);
                if (file != null && file["primary"] != null && file["primary"].Type == JNodeType.Bool && file["primary"].AsBool())
                {
                    picked = file;
                    break;
                }
            }

            picked = picked ?? files.Get(0);
            string url = JsonFields.String(picked, "url");
            string fileName = JsonFields.String(picked, "filename");
            if (string.IsNullOrEmpty(url) || string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            var entry = new ProjectFileEntry
            {
                FileId = JsonFields.String(version, "id"),
                DisplayName = JsonFields.String(version, "name") ?? JsonFields.String(version, "version_number"),
                FileName = fileName,
                Url = url,
                Sha1 = JsonFields.String(picked["hashes"], "sha1"),
                Size = JsonFields.Long(picked, "size", -1),
                ReleaseType = JsonFields.String(version, "version_type") ?? "release",
                PublishTime = ParseFileTime(JsonFields.String(version, "date_published")),
            };
            AppendStrings(entry.GameVersions, version["game_versions"]);
            AppendStrings(entry.Loaders, version["loaders"]);
            return entry;
        }

        private static DateTimeOffset? ParseFileTime(string text)
        {
            DateTimeOffset value;
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            return DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out value)
                ? value
                : (DateTimeOffset?)null;
        }

        private static DateTime ParseTime(string text)
        {
            DateTime value;
            if (string.IsNullOrEmpty(text))
            {
                return DateTime.MinValue;
            }

            return DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out value)
                ? value
                : DateTime.MinValue;
        }

        internal static void AppendStrings(List<string> target, JNode array)
        {
            if (array == null || array.Type != JNodeType.Array)
            {
                return;
            }

            for (int i = 0; i < array.Count; i++)
            {
                JNode item = array.Get(i);
                if (item != null && item.Type == JNodeType.String)
                {
                    target.Add(item.AsString());
                }
            }
        }
    }
}
