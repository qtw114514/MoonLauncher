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

    public sealed class VersionList
    {
        private static readonly TimeSpan DiskCacheTtl = TimeSpan.FromMinutes(10);

        private readonly IHttpClient _http;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly RacingDownloader _racer;
        private readonly string _cachePath;

        public VersionList(IHttpClient http, MoonLauncher.Core.Settings.Settings settings, RacingDownloader racer)
            : this(http, settings, racer, null)
        {
        }

        public VersionList(IHttpClient http, MoonLauncher.Core.Settings.Settings settings, RacingDownloader racer, string cachePath)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
            _settings = settings;
            _racer = racer;
            _cachePath = cachePath;
        }

        public Task<List<VersionEntry>> FetchAsync(CancellationToken cancellationToken)
        {
            return FetchAsync(false, cancellationToken);
        }

        public async Task<List<VersionEntry>> FetchAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (!forceRefresh)
            {
                List<VersionEntry> cached = TryReadCache(true);
                if (cached != null)
                {
                    return cached;
                }
            }

            try
            {
                string rawJson = await FetchManifestTextAsync(cancellationToken).ConfigureAwait(false);
                List<VersionEntry> entries = ParseEntries(JNode.Parse(rawJson));
                if (entries.Count == 0)
                {
                    throw new FormatException("version manifest contains no valid entries");
                }

                TryWriteCache(rawJson);
                return entries;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                List<VersionEntry> stale = TryReadCache(false);
                if (stale != null)
                {
                    return stale;
                }

                throw;
            }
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

        private static List<VersionEntry> ParseEntries(JNode json)
        {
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

        private async Task<string> FetchManifestTextAsync(CancellationToken cancellationToken)
        {
            List<string> urls = MirrorUrls.VersionManifestUrls(_settings);
            Exception lastError = null;
            if (_racer != null)
            {
                string tempPath = Path.Combine(Path.GetTempPath(), "ml-manifest-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    await _racer.DownloadAsync(urls, tempPath, null, cancellationToken).ConfigureAwait(false);
                    string text = File.ReadAllText(tempPath);
                    JNode.Parse(text);
                    return text;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
                finally
                {
                    TryDelete(tempPath);
                }
            }

            try
            {
                return await SourceRacer.GetStringAsync(
                    _http,
                    urls,
                    cancellationToken,
                    text =>
                    {
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            return false;
                        }

                        JNode.Parse(text);
                        return true;
                    }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private List<VersionEntry> TryReadCache(bool requireFresh)
        {
            if (string.IsNullOrEmpty(_cachePath) || !File.Exists(_cachePath))
            {
                return null;
            }

            try
            {
                if (requireFresh && DateTime.UtcNow - File.GetLastWriteTimeUtc(_cachePath) >= DiskCacheTtl)
                {
                    return null;
                }

                string text = File.ReadAllText(_cachePath);
                List<VersionEntry> entries = ParseEntries(JNode.Parse(text));
                return entries.Count > 0 ? entries : null;
            }
            catch
            {
                return null;
            }
        }

        private void TryWriteCache(string rawJson)
        {
            if (string.IsNullOrEmpty(_cachePath) || string.IsNullOrEmpty(rawJson))
            {
                return;
            }

            string tempPath = _cachePath + ".tmp";
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(_cachePath));
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(tempPath, rawJson);
                if (File.Exists(_cachePath))
                {
                    File.Delete(_cachePath);
                }

                File.Move(tempPath, _cachePath);
            }
            catch
            {
                TryDelete(tempPath);
            }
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
