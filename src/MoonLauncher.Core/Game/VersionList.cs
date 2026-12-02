using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game
{
    public sealed class VersionEntry
    {
        public string Id { get; set; }
        public string Type { get; set; }
        public DateTime ReleaseTime { get; set; }
        public string Url { get; set; }
        public string Sha1 { get; set; }
    }

    // version_manifest_v2 的拉取与解析；清单内容不内置，永远从上游实时获取
    public sealed class VersionList
    {
        private readonly IHttpClient _http;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly RacingDownloader _racer;

        // racer 提供多路竞速；缺省按镜像表顺序逐个降级
        public VersionList(IHttpClient http, MoonLauncher.Core.Settings.Settings settings, RacingDownloader racer)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
            _settings = settings;
            _racer = racer;
        }

        public async Task<List<VersionEntry>> FetchAsync(CancellationToken cancellationToken)
        {
            JNode json = await FetchManifestJson(cancellationToken).ConfigureAwait(false);
            var entries = new List<VersionEntry>();
            JNode versions = json != null ? json["versions"] : null;
            if (versions == null || versions.Type != JNodeType.Array)
            {
                throw new FormatException(L.Game.VersionManifestInvalid);
            }

            for (int i = 0; i < versions.Count; i++)
            {
                JNode node = versions.Get(i);
                entries.Add(new VersionEntry
                {
                    Id = JsonFields.String(node, "id"),
                    Type = JsonFields.String(node, "type"),
                    Url = JsonFields.String(node, "url"),
                    Sha1 = JsonFields.String(node, "sha1"),
                    ReleaseTime = ParseReleaseTime(JsonFields.String(node, "releaseTime")),
                });
            }

            return entries;
        }

        public static VersionEntry FindById(IList<VersionEntry> entries, string id)
        {
            if (entries == null || id == null)
            {
                return null;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].Id, id, StringComparison.Ordinal))
                {
                    return entries[i];
                }
            }

            return null;
        }

        private async Task<JNode> FetchManifestJson(CancellationToken cancellationToken)
        {
            List<string> urls = MirrorUrls.VersionManifestUrls(_settings);
            Exception lastError = null;
            if (_racer != null)
            {
                string tempPath = Path.Combine(Path.GetTempPath(), "ml-manifest-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    await _racer.DownloadAsync(urls, tempPath, null, cancellationToken).ConfigureAwait(false);
                    return JNode.Parse(File.ReadAllText(tempPath));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // 竞速流可能在读完后截断；再按源顺序走一次普通请求
                    lastError = ex;
                }
                finally
                {
                    TryDelete(tempPath);
                }
            }

            foreach (string url in urls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await _http.GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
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

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private static DateTime ParseReleaseTime(string text)
        {
            DateTime value;
            return text != null
                && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)
                ? value
                : DateTime.MinValue;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }
}
