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
    // 启动器不内置 API Key：设置键 content.curseforgeApiKey，留空时本源的每个方法都抛
    // InvalidOperationException（词条 curseforge.keyMissing），调用方捕获后禁用该源
    public sealed class CurseForgeProvider : IContentProvider
    {
        public const string ApiBase = "https://api.curseforge.com/v1";

        // CurseForge 的 Minecraft 游戏 id
        public const int GameId = 432;

        private const int SearchPageSize = 20;
        private const int FilesPageSize = 50;

        private readonly IHttpClient _http;
        private readonly Func<string> _apiKey;

        public CurseForgeProvider(IHttpClient http, string apiKey)
            : this(http, () => apiKey)
        {
        }

        public CurseForgeProvider(IHttpClient http, Func<string> apiKey)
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
        }

        public ContentSource Source
        {
            get { return ContentSource.CurseForge; }
        }

        public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, CancellationToken cancellationToken)
        {
            return SearchAsync(query, mcVersion, type, VersionLoader.Vanilla, cancellationToken);
        }

        public async Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Dictionary<string, string> headers = RequireKey();

            string url = ApiBase + "/mods/search?gameId=" + GameId
                + "&classId=" + ClassId(type)
                + "&sortField=1&sortOrder=desc&index=0&pageSize=" + SearchPageSize;
            if (!string.IsNullOrWhiteSpace(query))
            {
                url += "&searchFilter=" + Uri.EscapeDataString(query.Trim());
            }

            if (!string.IsNullOrWhiteSpace(mcVersion))
            {
                url += "&gameVersion=" + Uri.EscapeDataString(mcVersion.Trim());
            }

            int loaderType = ModLoaderType(loader);
            if (loaderType > 0)
            {
                url += "&modLoaderType=" + loaderType;
            }

            JNode json = await _http.GetJsonAsync(url, headers).ConfigureAwait(false);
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
            Dictionary<string, string> headers = RequireKey();
            string escaped = Uri.EscapeDataString(projectId);
            JNode json = await _http.GetJsonAsync(ApiBase + "/mods/" + escaped, headers).ConfigureAwait(false);
            if (json == null || json["data"] == null || json["data"].Type != JNodeType.Object)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            var details = new ProjectDetails();
            FillDetails(details, json["data"]);

            // 完整介绍是单独的接口；拿不到就只留 summary，不影响详情页其余部分
            try
            {
                JNode description = await _http.GetJsonAsync(ApiBase + "/mods/" + escaped + "/description", headers).ConfigureAwait(false);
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
            Dictionary<string, string> headers = RequireKey();
            string url = ApiBase + "/mods/" + Uri.EscapeDataString(projectId) + "/files?pageSize=" + FilesPageSize;
            if (!string.IsNullOrWhiteSpace(mcVersion))
            {
                url += "&gameVersion=" + Uri.EscapeDataString(mcVersion.Trim());
            }

            int loaderType = ModLoaderType(loader);
            if (loaderType > 0)
            {
                url += "&modLoaderType=" + loaderType;
            }

            JNode json = await _http.GetJsonAsync(url, headers).ConfigureAwait(false);
            return ParseFileList(json);
        }

        // 整合包导入用：由 fileId 查文件信息。curseforge 整合包清单只给 fileID，下载地址要再查这个接口
        public async Task<Dictionary<string, ProjectFileEntry>> GetFilesByIdsAsync(IEnumerable<string> fileIds, CancellationToken cancellationToken)
        {
            Dictionary<string, string> headers = RequireKey();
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
            JNode json = await _http.PostJsonAsync(ApiBase + "/mods/files", body, headers).ConfigureAwait(false);
            var map = new Dictionary<string, ProjectFileEntry>(StringComparer.Ordinal);
            foreach (ProjectFileEntry entry in ParseFileList(json))
            {
                map[entry.FileId] = entry;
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

        private Dictionary<string, string> RequireKey()
        {
            string key = _apiKey() ?? string.Empty;
            key = key.Trim();
            if (key.Length == 0)
            {
                throw new InvalidOperationException(L.Content.CurseForge.KeyMissing);
            }

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "x-api-key", key },
            };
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
            };

            // 作者关闭第三方分发时 downloadUrl 为 null，按 forgecdn 路径规则拼 CDN 地址
            if (string.IsNullOrEmpty(entry.Url))
            {
                long numericId = ParseLong(id);
                entry.Url = "https://edge.forgecdn.net/files/" + (numericId / 1000) + "/" + (numericId % 1000) + "/" + Uri.EscapeDataString(fileName);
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
    }
}
