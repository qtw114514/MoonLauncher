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
    // CurseForge Core API v1，文档 https://docs.curseforge.com/rest-api/
    // 启动器不内置 API Key：设置键 content.curseforgeApiKey
    // 没填 Key 或官方源请求失败时按 mirrors.mcim 开关回退 MCIM 镜像（镜像不需要 x-api-key）
    public sealed class CurseForgeProvider : IContentProvider
    {
        public const string ApiBase = "https://api.curseforge.com/v1";

        // MCIM 按 /<源>/<原 API 路径> 镜像 CurseForge
        public const string MirrorBase = "https://mod.mcimirror.top/curseforge/v1";

        // CurseForge 的 Minecraft 游戏 id
        public const int GameId = 432;

        private const int SearchPageSize = 50;
        private const int FilesPageSize = 50;

        private readonly IHttpClient _http;
        private readonly Func<string> _apiKey;
        private readonly Func<bool> _mirrorEnabled;
        private readonly MoonLauncher.Core.Settings.Settings _settings;

        public CurseForgeProvider(IHttpClient http, string apiKey, Func<bool> mirrorEnabled = null)
            : this(http, () => apiKey, mirrorEnabled)
        {
        }

        public CurseForgeProvider(IHttpClient http, string apiKey, MoonLauncher.Core.Settings.Settings settings)
            : this(http, apiKey, () => settings != null && settings.GetBool("mirrors.mcim", true))
        {
            _settings = settings;
        }

        public CurseForgeProvider(IHttpClient http, Func<string> apiKey, MoonLauncher.Core.Settings.Settings settings)
            : this(http, apiKey, () => settings != null && settings.GetBool("mirrors.mcim", true))
        {
            _settings = settings;
        }

        public CurseForgeProvider(IHttpClient http, Func<string> apiKey, Func<bool> mirrorEnabled = null)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (apiKey == null)
            {
                throw new ArgumentNullException("apiKey");
            }

            _http = http;
            _apiKey = apiKey;
            _mirrorEnabled = mirrorEnabled;
            var netHttp = http as NetHttpClient;
            _settings = netHttp == null ? null : netHttp.Settings;
        }

        public ContentSource Source
        {
            get { return ContentSource.CurseForge; }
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
            cancellationToken.ThrowIfCancellationRequested();

            string path = "/mods/search?gameId=" + GameId
                + "&classId=" + ClassId(type)
                + "&sortField=" + SortField(sort) + "&sortOrder=desc&index=" + Math.Max(0, offset) + "&pageSize=" + SearchPageSize;
            if (!string.IsNullOrWhiteSpace(query))
            {
                path += "&searchFilter=" + Uri.EscapeDataString(query.Trim());
            }

            if (!string.IsNullOrWhiteSpace(mcVersion))
            {
                path += "&gameVersion=" + Uri.EscapeDataString(mcVersion.Trim());
            }

            int loaderType = ModLoaderType(loader);
            if (loaderType > 0)
            {
                path += "&modLoaderType=" + loaderType;
            }

            JNode json = await GetJsonWithFallbackAsync(path, cancellationToken).ConfigureAwait(false);
            var hits = new List<SearchHit>();
            JNode list = json == null ? null : json["data"];
            if (list != null && list.Type == JNodeType.Array)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    hits.Add(ParseMod(list.Get(i)));
                }
            }

            return hits;
        }

        public async Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(projectId))
            {
                throw new ArgumentNullException("projectId");
            }

            cancellationToken.ThrowIfCancellationRequested();
            string escaped = Uri.EscapeDataString(projectId);
            JNode json = await GetJsonWithFallbackAsync("/mods/" + escaped, cancellationToken).ConfigureAwait(false);
            if (json == null || json["data"] == null || json["data"].Type != JNodeType.Object)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            var details = new ProjectDetails();
            FillDetails(details, json["data"]);

            // 完整介绍是单独的接口；拿不到就只留 summary，不影响详情页其余部分
            try
            {
                JNode description = await GetJsonWithFallbackAsync("/mods/" + escaped + "/description", cancellationToken).ConfigureAwait(false);
                if (description != null)
                {
                    details.Body = JsonFields.String(description, "data");
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                Logging.Log.Warn("curseforge description failed for " + projectId + ": " + ex.Message);
            }

            return details;
        }

        // mcVersion 为空返回第一页（最多 FilesPageSize 个）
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
            string path = "/mods/" + Uri.EscapeDataString(projectId) + "/files?pageSize=" + FilesPageSize;
            if (!string.IsNullOrWhiteSpace(mcVersion))
            {
                path += "&gameVersion=" + Uri.EscapeDataString(mcVersion.Trim());
            }

            int loaderType = ModLoaderType(loader);
            if (loaderType > 0)
            {
                path += "&modLoaderType=" + loaderType;
            }

            JNode json = await GetJsonWithFallbackAsync(path, cancellationToken).ConfigureAwait(false);
            JNode list = json == null ? null : json["data"];
            // 镜像降级会返回空 body 或错误结构（无 data 数组）；这与「真的没有文件」必须区分，
            // 否则调用方会把源故障报成「没有找到适配文件」
            if (list == null || list.Type != JNodeType.Array)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            return ParseFileList(json);
        }

        // 整合包导入用：由 fileId 查文件信息。curseforge 整合包清单只给 fileID，下载地址要再查这个接口
        public async Task<Dictionary<string, ProjectFileEntry>> GetFilesByIdsAsync(IEnumerable<string> fileIds, CancellationToken cancellationToken)
        {
            var ids = JNode.CreateArray();
            foreach (string fileId in fileIds)
            {
                if (!string.IsNullOrEmpty(fileId))
                {
                    ids.Add(JNode.CreateNumber(ParseLong(fileId)));
                }
            }

            var body = JNode.CreateObject();
            body["fileIds"] = ids;
            cancellationToken.ThrowIfCancellationRequested();
            JNode json = await PostJsonWithFallbackAsync("/mods/files", body, cancellationToken).ConfigureAwait(false);
            var map = new Dictionary<string, ProjectFileEntry>(StringComparer.Ordinal);
            foreach (ProjectFileEntry entry in ParseFileList(json))
            {
                map[entry.FileId] = entry;
            }

            return map;
        }

        public async Task<Dictionary<string, int>> GetProjectClassIdsAsync(IEnumerable<string> projectIds, CancellationToken cancellationToken)
        {
            var ids = JNode.CreateArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string projectId in projectIds)
            {
                if (!string.IsNullOrEmpty(projectId) && seen.Add(projectId))
                {
                    ids.Add(JNode.CreateNumber(ParseLong(projectId)));
                }
            }

            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            if (ids.Count == 0)
            {
                return map;
            }

            var body = JNode.CreateObject();
            body["modIds"] = ids;
            cancellationToken.ThrowIfCancellationRequested();
            JNode json = await PostJsonWithFallbackAsync("/mods", body, cancellationToken).ConfigureAwait(false);
            JNode list = json == null ? null : json["data"];
            if (list == null || list.Type != JNodeType.Array)
            {
                return map;
            }

            for (int i = 0; i < list.Count; i++)
            {
                JNode item = list.Get(i);
                string id = IdOf(item, "id");
                int classId = JsonFields.Int(item, "classId", 0);
                if (!string.IsNullOrEmpty(id) && classId > 0)
                {
                    map[id] = classId;
                }
            }

            return map;
        }

        // CurseForge 的 id 字段是 JSON 数字，统一转成不变区配的字符串
        internal static string IdOf(JNode node, string key)
        {
            if (node == null || node.Type != JNodeType.Object)
            {
                return null;
            }

            JNode value = node[key];
            if (value == null)
            {
                return null;
            }

            if (value.Type == JNodeType.String)
            {
                return value.AsString();
            }

            return value.Type == JNodeType.Number
                ? ((long)value.AsNumber()).ToString(CultureInfo.InvariantCulture)
                : null;
        }

        // CF sortField：1 Featured、2 Popularity、3 LastUpdated、6 TotalDownloads、7 CreationDate
        internal static int SortField(string sort)
        {
            switch (sort)
            {
                case ContentSortOrder.Downloads:
                    return 6;
                case ContentSortOrder.Updated:
                    return 3;
                case ContentSortOrder.Newest:
                    return 7;
                default:
                    return 1;
            }
        }

        internal static int ClassId(ContentProjectType type)
        {
            switch (type)
            {
                case ContentProjectType.Modpack:
                    return 4471;
                case ContentProjectType.ResourcePack:
                    return 12;
                case ContentProjectType.DataPack:
                    return 6945;
                case ContentProjectType.Shader:
                    return 6552;
                default:
                    return 6;
            }
        }

        internal static int ModLoaderType(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge:
                    return 1;
                case VersionLoader.Fabric:
                    return 4;
                case VersionLoader.Quilt:
                    return 5;
                case VersionLoader.NeoForge:
                    return 6;
                default:
                    return 0;
            }
        }

        private async Task<JNode> GetJsonWithFallbackAsync(string path, CancellationToken cancellationToken)
        {
            Dictionary<string, string> headers = TryKeyHeaders();
            if (headers == null && !MirrorEnabled())
            {
                throw new InvalidOperationException(L.Content.CurseForge.KeyMissing);
            }

            Exception lastError = null;
            foreach (string url in CandidateUrls(path, headers != null))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    Dictionary<string, string> requestHeaders = url.StartsWith(ApiBase, StringComparison.OrdinalIgnoreCase) ? headers : null;
                    return await _http.GetJsonAsync(url, requestHeaders, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw lastError;
        }

        private async Task<JNode> PostJsonWithFallbackAsync(string path, JNode body, CancellationToken cancellationToken)
        {
            Dictionary<string, string> headers = TryKeyHeaders();
            if (headers == null && !MirrorEnabled())
            {
                throw new InvalidOperationException(L.Content.CurseForge.KeyMissing);
            }

            Exception lastError = null;
            foreach (string url in CandidateUrls(path, headers != null))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    Dictionary<string, string> requestHeaders = url.StartsWith(ApiBase, StringComparison.OrdinalIgnoreCase) ? headers : null;
                    return await _http.PostJsonAsync(url, body, requestHeaders, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw lastError;
        }

        private IList<string> CandidateUrls(string path, bool officialAvailable)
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
            if (officialFirst && officialAvailable)
            {
                urls.Add(ApiBase + path);
            }

            urls.Add(MirrorBase + path);
            if (!officialFirst && officialAvailable)
            {
                urls.Add(ApiBase + path);
            }

            return urls;
        }

        private Dictionary<string, string> TryKeyHeaders()
        {
            string key = (_apiKey() ?? string.Empty).Trim();
            if (key.Length == 0)
            {
                return null;
            }

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "x-api-key", key },
            };
        }

        private bool MirrorEnabled()
        {
            bool officialOnly = _settings != null && string.Equals(
                _settings.GetString("download.modSource", MirrorRules.ModeMirrorFirst),
                MirrorRules.ModeOfficialOnly,
                StringComparison.OrdinalIgnoreCase);
            return !officialOnly && _mirrorEnabled != null && _mirrorEnabled();
        }

        private static void FillDetails(ProjectDetails details, JNode mod)
        {
            details.Source = ContentSource.CurseForge;
            details.ProjectId = IdOf(mod, "id");
            details.Name = JsonFields.String(mod, "name");
            details.Description = JsonFields.String(mod, "summary");
            details.Downloads = JsonFields.Long(mod, "downloadCount", 0);
            details.WebUrl = JsonFields.String(mod["links"], "websiteUrl");
            details.IconUrl = JsonFields.String(mod["logo"], "thumbnailUrl");
            details.UpdatedAtUtc = ParseTime(mod["dateModified"]);
            details.CreatedAtUtc = ParseTime(mod["dateCreated"]);
            if (string.IsNullOrEmpty(details.IconUrl))
            {
                details.IconUrl = JsonFields.String(mod["logo"], "url");
            }

            JNode authors = mod["authors"];
            if (authors != null && authors.Type == JNodeType.Array && authors.Count > 0)
            {
                details.Author = JsonFields.String(authors.Get(0), "name");
            }

            JNode indexes = mod["latestFilesIndexes"];
            if (indexes != null && indexes.Type == JNodeType.Array)
            {
                for (int i = 0; i < indexes.Count; i++)
                {
                    string version = JsonFields.String(indexes.Get(i), "gameVersion");
                    if (IsMcVersion(version) && !details.GameVersions.Contains(version))
                    {
                        details.GameVersions.Add(version);
                    }
                }
            }
        }

        private static SearchHit ParseMod(JNode mod)
        {
            var details = new ProjectDetails();
            FillDetails(details, mod);
            return new SearchHit
            {
                Source = details.Source,
                ProjectId = details.ProjectId,
                Name = details.Name,
                Author = details.Author,
                Description = details.Description,
                Downloads = details.Downloads,
                IconUrl = details.IconUrl,
                UpdatedAtUtc = details.UpdatedAtUtc,
                CreatedAtUtc = details.CreatedAtUtc,
                GameVersions = details.GameVersions,
            };
        }

        private static List<ProjectFileEntry> ParseFileList(JNode json)
        {
            var files = new List<ProjectFileEntry>();
            JNode list = json == null ? null : json["data"];
            if (list == null || list.Type != JNodeType.Array)
            {
                return files;
            }

            for (int i = 0; i < list.Count; i++)
            {
                ProjectFileEntry entry = ParseFile(list.Get(i));
                if (entry != null)
                {
                    files.Add(entry);
                }
            }

            return files;
        }

        private static ProjectFileEntry ParseFile(JNode file)
        {
            string id = IdOf(file, "id");
            string fileName = JsonFields.String(file, "fileName");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(fileName))
            {
                return null;
            }

            var entry = new ProjectFileEntry
            {
                FileId = id,
                DisplayName = JsonFields.String(file, "displayName") ?? fileName,
                FileName = fileName,
                Url = JsonFields.String(file, "downloadUrl"),
                Size = JsonFields.Long(file, "fileLength", -1),
                PublishTime = ParseFileTime(file["fileDate"]),
            };

            // 作者关闭第三方分发时 downloadUrl 为 null，按 forgecdn 路径规则拼 CDN 地址；
            // mediafilez 与 edge 同路径，实测更快，作备用候选
            if (string.IsNullOrEmpty(entry.Url))
            {
                long numericId = ParseLong(id);
                string cdnPath = "/files/" + (numericId / 1000) + "/" + (numericId % 1000) + "/" + Uri.EscapeDataString(fileName);
                entry.Url = "https://edge.forgecdn.net" + cdnPath;
                entry.AltUrls.Add("https://mediafilez.forgecdn.net" + cdnPath);
            }

            int releaseType = JsonFields.Int(file, "releaseType", 1);
            entry.ReleaseType = releaseType == 2 ? "beta" : releaseType == 3 ? "alpha" : "release";

            JNode hashes = file["hashes"];
            if (hashes != null && hashes.Type == JNodeType.Array)
            {
                for (int i = 0; i < hashes.Count; i++)
                {
                    if (JsonFields.Int(hashes.Get(i), "algo", 0) == 1)
                    {
                        entry.Sha1 = JsonFields.String(hashes.Get(i), "value");
                        break;
                    }
                }
            }

            // gameVersions 同时携带 MC 版本和加载器名字
            JNode versions = file["gameVersions"];
            if (versions != null && versions.Type == JNodeType.Array)
            {
                for (int i = 0; i < versions.Count; i++)
                {
                    JNode item = versions.Get(i);
                    if (item == null || item.Type != JNodeType.String)
                    {
                        continue;
                    }

                    string value = item.AsString();
                    if (IsMcVersion(value))
                    {
                        entry.GameVersions.Add(value);
                    }
                    else if (IsLoader(value))
                    {
                        entry.Loaders.Add(value);
                    }
                }
            }

            return entry;
        }

        private static bool IsLoader(string value)
        {
            return string.Equals(value, "forge", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "neoforge", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "fabric", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "quilt", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsMcVersion(string value)
        {
            return !string.IsNullOrEmpty(value) && char.IsDigit(value[0]) && value.Contains(".");
        }

        private static long ParseLong(string value)
        {
            long result;
            return long.TryParse(value, out result) ? result : 0;
        }

        private static DateTimeOffset? ParseFileTime(JNode node)
        {
            DateTime value = ParseTime(node);
            return value == DateTime.MinValue ? (DateTimeOffset?)null : new DateTimeOffset(value);
        }

        // dateCreated/dateModified 可能是 epoch 秒（数字）或 ISO 8601 字符串，两种都收
        private static DateTime ParseTime(JNode node)
        {
            if (node == null)
            {
                return DateTime.MinValue;
            }

            if (node.Type == JNodeType.Number)
            {
                long epoch = (long)node.AsNumber();
                return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch);
            }

            if (node.Type != JNodeType.String)
            {
                return DateTime.MinValue;
            }

            DateTime value;
            return DateTime.TryParse(
                node.AsString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out value)
                ? value
                : DateTime.MinValue;
        }
    }
}
