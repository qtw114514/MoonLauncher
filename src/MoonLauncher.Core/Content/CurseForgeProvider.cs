using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Content
{
    public sealed class CurseForgeProvider : IContentProvider
    {
        public const string ApiBase = "https://api.curseforge.com/v1";
        public const string BuiltInApiKey = "$2a$10$YwLreKrZ.cUiIteQH1eNU.kKUidi.1SvE5O9a4nj7oMqua84i/MfK";

        public const string MirrorBase = "https://mod.mcimirror.top/curseforge/v1";

        public const int GameId = 432;

        private const int SearchPageSize = 50;
        private const int FilesPageSize = 50;

        private readonly IHttpClient _http;
        private readonly Func<string> _apiKey;
        private readonly Func<bool> _mirrorEnabled;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly SemaphoreSlim _categoryLock = new SemaphoreSlim(1, 1);
        private readonly Dictionary<int, List<CategoryEntry>> _categoryCache = new Dictionary<int, List<CategoryEntry>>();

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

            int classId = ClassId(type);
            string path = "/mods/search?gameId=" + GameId
                + "&classId=" + classId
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

            if (!string.IsNullOrWhiteSpace(category))
            {
                string categoryQuery = await ResolveCategoryQueryAsync(classId, category.Trim(), cancellationToken).ConfigureAwait(false);
                path += categoryQuery;
            }

            JNode json = await GetJsonWithFallbackAsync(path, cancellationToken).ConfigureAwait(false);
            if (json == null || json.Type != JNodeType.Object)
            {
                throw new FormatException("CurseForge search response is not an object.");
            }

            JNode list = json["data"];
            if (list == null || list.Type != JNodeType.Array)
            {
                throw new FormatException("CurseForge search response missing data array.");
            }

            var hits = new List<SearchHit>();
            int resultCount = list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                JNode mod = list.Get(i);
                if (loader == VersionLoader.OptiFine && !MatchesOptiFineMod(mod))
                {
                    continue;
                }

                hits.Add(ParseMod(mod));
            }

            var page = new ContentSearchPage { Hits = hits, HasMore = resultCount >= SearchPageSize };
            JNode pagination = json == null ? null : json["pagination"];
            if (pagination != null && pagination.Type == JNodeType.Object)
            {
                int pageIndex = JsonFields.Int(pagination, "index", Math.Max(0, offset));
                int rawResultCount = JsonFields.Int(pagination, "resultCount", resultCount);
                int totalCount = JsonFields.Int(pagination, "totalCount", pageIndex + rawResultCount);
                page.HasMore = rawResultCount > 0 && pageIndex + rawResultCount < totalCount;
            }

            return page;
        }

        public async Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(projectId))
            {
                throw new ArgumentNullException("projectId");
            }

            cancellationToken.ThrowIfCancellationRequested();
            string escaped = Uri.EscapeDataString(projectId);
            Task<JNode> modTask = GetJsonWithFallbackAsync("/mods/" + escaped, cancellationToken);
            Task<JNode> descriptionTask = TryGetDescriptionAsync(projectId, escaped, cancellationToken);
            await Task.WhenAll(modTask, descriptionTask).ConfigureAwait(false);

            JNode json = modTask.Result;
            if (json == null || json["data"] == null || json["data"].Type != JNodeType.Object)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            var details = new ProjectDetails();
            FillDetails(details, json["data"]);

            JNode description = descriptionTask.Result;
            if (description != null)
            {
                details.Body = JsonFields.String(description, "data");
            }

            return details;
        }

        private async Task<JNode> TryGetDescriptionAsync(string projectId, string escapedId, CancellationToken cancellationToken)
        {
            try
            {
                return await GetJsonWithFallbackAsync("/mods/" + escapedId + "/description", cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                Logging.Log.Warn("curseforge description failed for " + projectId + ": " + ex.Message);
                return null;
            }
        }

        private const int MaxFilePages = 3;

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
            string basePath = "/mods/" + Uri.EscapeDataString(projectId) + "/files?pageSize=" + FilesPageSize;
            if (!string.IsNullOrWhiteSpace(mcVersion))
            {
                basePath += "&gameVersion=" + Uri.EscapeDataString(mcVersion.Trim());
            }

            int loaderType = ModLoaderType(loader);
            if (loaderType > 0)
            {
                basePath += "&modLoaderType=" + loaderType;
            }

            var all = new List<ProjectFileEntry>();
            JNode firstJson = await GetJsonWithFallbackAsync(basePath, cancellationToken).ConfigureAwait(false);
            JNode firstList = firstJson == null ? null : firstJson["data"];
            if (firstList == null || firstList.Type != JNodeType.Array)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            AppendFilteredFiles(all, ParseFileList(firstJson), loader);

            JNode pagination = firstJson["pagination"];
            if (pagination == null || pagination.Type != JNodeType.Object)
            {
                return all;
            }

            int firstCount = JsonFields.Int(pagination, "resultCount", firstList.Count);
            int totalCount = JsonFields.Int(pagination, "totalCount", 0);
            if (firstCount <= 0 || firstCount >= totalCount)
            {
                return all;
            }

            var pageTasks = new List<Task<JNode>>();
            int nextIndex = firstCount;
            for (int page = 1; page < MaxFilePages && nextIndex < totalCount; page++)
            {
                string pagePath = basePath + "&index=" + nextIndex;
                pageTasks.Add(TryGetFilePageAsync(pagePath, cancellationToken));
                nextIndex += firstCount;
            }

            JNode[] pages = await Task.WhenAll(pageTasks).ConfigureAwait(false);
            for (int i = 0; i < pages.Length; i++)
            {
                JNode pageJson = pages[i];
                JNode pageList = pageJson == null ? null : pageJson["data"];
                if (pageList == null || pageList.Type != JNodeType.Array)
                {
                    break;
                }

                AppendFilteredFiles(all, ParseFileList(pageJson), loader);
            }

            return all;
        }

        private async Task<JNode> TryGetFilePageAsync(string path, CancellationToken cancellationToken)
        {
            try
            {
                return await GetJsonWithFallbackAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        private static void AppendFilteredFiles(List<ProjectFileEntry> target, List<ProjectFileEntry> batch, VersionLoader loader)
        {
            for (int i = 0; i < batch.Count; i++)
            {
                if (loader == VersionLoader.OptiFine && !MatchesOptiFineFile(batch[i]))
                {
                    continue;
                }

                target.Add(batch[i]);
            }
        }

        private static bool MatchesOptiFineMod(JNode mod)
        {
            if (mod == null || mod.Type != JNodeType.Object)
            {
                return false;
            }

            return HasOptiFineTag(mod["latestFiles"]) || HasOptiFineTag(mod["latestFilesIndexes"]);
        }

        private static bool HasOptiFineTag(JNode files)
        {
            if (files == null || files.Type != JNodeType.Array)
            {
                return false;
            }

            for (int i = 0; i < files.Count; i++)
            {
                JNode file = files.Get(i);
                if (string.Equals(JsonFields.String(file, "gameVersion"), "optifine", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                JNode versions = file == null ? null : file["gameVersions"];
                if (versions == null || versions.Type != JNodeType.Array)
                {
                    continue;
                }

                for (int j = 0; j < versions.Count; j++)
                {
                    JNode version = versions.Get(j);
                    if (version != null && string.Equals(version.AsString(), "optifine", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool MatchesOptiFineFile(ProjectFileEntry entry)
        {
            if (entry == null)
            {
                return false;
            }

            for (int i = 0; i < entry.Loaders.Count; i++)
            {
                if (string.Equals(entry.Loaders[i], "optifine", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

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
                case ContentProjectType.World:
                    return 17;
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

        private Task<JNode> GetJsonWithFallbackAsync(string path, CancellationToken cancellationToken)
        {
            Dictionary<string, string> headers = TryKeyHeaders();
            if (headers == null && !MirrorEnabled())
            {
                throw new InvalidOperationException(L.Content.CurseForge.KeyMissing);
            }

            return SourceRacer.GetJsonAsync(
                _http,
                CandidateUrls(path, headers != null),
                url => url.StartsWith(ApiBase, StringComparison.OrdinalIgnoreCase) ? headers : null,
                cancellationToken);
        }

        private async Task<JNode> PostJsonWithFallbackAsync(string path, JNode body, CancellationToken cancellationToken)
        {
            Dictionary<string, string> headers = TryKeyHeaders();
            if (headers == null && !MirrorEnabled())
            {
                throw new InvalidOperationException(L.Content.CurseForge.KeyMissing);
            }

            Exception lastError = null;
            foreach (string url in MirrorRules.OrderByHealth(CandidateUrls(path, headers != null)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    Dictionary<string, string> requestHeaders = url.StartsWith(ApiBase, StringComparison.OrdinalIgnoreCase) ? headers : null;
                    JNode result = await _http.PostJsonAsync(url, body, requestHeaders, cancellationToken).ConfigureAwait(false);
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

        private IList<string> CandidateUrls(string path, bool officialAvailable)
        {
            var urls = new List<string>();
            if (!MirrorEnabled())
            {
                urls.Add(ApiBase + path);
                return urls;
            }

            bool officialFirst = officialAvailable && string.Equals(
                _settings == null ? MirrorRules.ModeOfficialFirst : _settings.GetString("download.modSource", MirrorRules.ModeOfficialFirst),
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

            JNode categories = mod["categories"];
            if (categories != null && categories.Type == JNodeType.Array)
            {
                for (int i = 0; i < categories.Count; i++)
                {
                    JNode item = categories.Get(i);
                    string mapped = ContentCategories.NormalizeCurseForge(
                        JsonFields.String(item, "slug"), JsonFields.Int(item, "id", 0));
                    ContentCategories.AddDistinct(details.Categories, mapped);
                }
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
            var hit = new SearchHit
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
            for (int i = 0; i < details.Categories.Count; i++)
            {
                hit.Categories.Add(details.Categories[i]);
            }

            return hit;
        }

        private async Task<string> ResolveCategoryQueryAsync(int classId, string category, CancellationToken cancellationToken)
        {
            try
            {
                List<CategoryEntry> entries = await GetCategoriesAsync(classId, cancellationToken).ConfigureAwait(false);
                string slug = ContentCategories.ToCurseForgeSlug(category);
                var ids = new List<int>();
                for (int i = 0; i < entries.Count; i++)
                {
                    CategoryEntry entry = entries[i];
                    if (string.Equals(entry.Slug, slug, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ContentCategories.NormalizeCurseForge(entry.Slug, entry.Id), category, StringComparison.Ordinal))
                    {
                        if (!ids.Contains(entry.Id))
                        {
                            ids.Add(entry.Id);
                        }

                        for (int j = 0; j < entries.Count; j++)
                        {
                            if (entries[j].ParentId == entry.Id && !ids.Contains(entries[j].Id))
                            {
                                ids.Add(entries[j].Id);
                            }
                        }
                    }
                }

                if (ids.Count == 1)
                {
                    return "&categoryId=" + ids[0];
                }

                if (ids.Count > 1)
                {
                    return "&categoryIds=" + string.Join(",", ids);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("resolve curseforge category failed: " + ex.Message);
            }

            return string.Empty;
        }

        private async Task<List<CategoryEntry>> GetCategoriesAsync(int classId, CancellationToken cancellationToken)
        {
            await _categoryLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                List<CategoryEntry> cached;
                if (_categoryCache.TryGetValue(classId, out cached))
                {
                    return cached;
                }

                JNode json = await GetJsonWithFallbackAsync("/categories?gameId=" + GameId + "&classId=" + classId, cancellationToken).ConfigureAwait(false);
                var entries = new List<CategoryEntry>();
                JNode data = json == null ? null : json["data"];
                if (data != null && data.Type == JNodeType.Array)
                {
                    for (int i = 0; i < data.Count; i++)
                    {
                        JNode item = data.Get(i);
                        entries.Add(new CategoryEntry
                        {
                            Id = JsonFields.Int(item, "id", 0),
                            Slug = JsonFields.String(item, "slug") ?? string.Empty,
                            ParentId = JsonFields.Int(item, "parentCategoryId", JsonFields.Int(item, "parentId", 0)),
                        });
                    }
                }

                _categoryCache[classId] = entries;
                return entries;
            }
            finally
            {
                _categoryLock.Release();
            }
        }

        private sealed class CategoryEntry
        {
            public int Id { get; set; }
            public string Slug { get; set; }
            public int ParentId { get; set; }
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

            if (string.IsNullOrEmpty(entry.Url))
            {
                long numericId = ParseLong(id);
                string cdnPath = "/files/" + (numericId / 1000) + "/" + (numericId % 1000) + "/" + Uri.EscapeDataString(fileName);
                entry.Url = "https://edge.forgecdn.net" + cdnPath;
                entry.AltUrls.Add("https://mediafilez.forgecdn.net" + cdnPath);
            }
            else
            {
                Uri cdnUri;
                if (Uri.TryCreate(entry.Url, UriKind.Absolute, out cdnUri)
                    && string.Equals(cdnUri.Host, "edge.forgecdn.net", StringComparison.OrdinalIgnoreCase))
                {
                    string fallback = "https://mediafilez.forgecdn.net" + cdnUri.PathAndQuery;
                    if (!entry.AltUrls.Contains(fallback))
                    {
                        entry.AltUrls.Add(fallback);
                    }
                }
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
                || string.Equals(value, "quilt", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "optifine", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsMcVersion(string value)
        {
            if (string.IsNullOrEmpty(value) || !char.IsDigit(value[0]))
            {
                return false;
            }

            if (value.Contains("."))
            {
                return true;
            }

            return value.Length >= 6
                && char.IsDigit(value[0])
                && char.IsDigit(value[1])
                && (value[2] == 'w' || value[2] == 'W')
                && char.IsDigit(value[3])
                && char.IsDigit(value[4]);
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

        private static DateTime ParseTime(JNode node)
        {
            if (node == null)
            {
                return DateTime.MinValue;
            }

            if (node.Type == JNodeType.Number)
            {
                double raw = node.AsNumber();
                if (double.IsNaN(raw) || double.IsInfinity(raw))
                {
                    return DateTime.MinValue;
                }

                long epoch = (long)raw;
                if (epoch > 100000000000L || epoch < -100000000000L)
                {
                    epoch /= 1000L;
                }

                if (epoch < -62135596800L || epoch > 253402300799L)
                {
                    return DateTime.MinValue;
                }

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
