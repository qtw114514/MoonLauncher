using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Plugins
{
    public sealed class WidgetResourceService : IWidgetResourceService
    {
        public const int MaxUrlLength = 2048;
        public const long MaxJsonBytes = 512L * 1024;
        public const long MaxTextBytes = 512L * 1024;
        public const long MaxImageBytes = 2L * 1024 * 1024;
        public const int RequestTimeoutSeconds = 10;
        public const int MaxRegexPatternLength = 512;
        public const int RegexTimeoutMilliseconds = 100;
        public const int MaxListItems = 10;
        public const int MinCacheSeconds = 60;
        public const int MaxCacheSeconds = 86400;
        private const int MaxRedirects = 3;

        private readonly string _cacheDirectory;
        private readonly Func<DownloadItem, DownloadOptions, CancellationToken, Task<string>> _downloadAsync;
        private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolveAddresses;
        private readonly HttpMessageHandler _httpHandler;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new ConcurrentDictionary<string, SemaphoreSlim>();

        public WidgetResourceService(Downloader downloader, string cacheDirectory)
            : this(downloader, cacheDirectory, null, null, null)
        {
        }

        internal WidgetResourceService(
            Downloader downloader,
            string cacheDirectory,
            Func<DownloadItem, DownloadOptions, CancellationToken, Task<string>> downloadAsync)
            : this(downloader, cacheDirectory, downloadAsync, null, null)
        {
        }

        internal WidgetResourceService(
            Downloader downloader,
            string cacheDirectory,
            Func<DownloadItem, DownloadOptions, CancellationToken, Task<string>> downloadAsync,
            Func<string, CancellationToken, Task<IPAddress[]>> resolveAddresses)
            : this(downloader, cacheDirectory, downloadAsync, resolveAddresses, null)
        {
        }

        internal WidgetResourceService(
            Downloader downloader,
            string cacheDirectory,
            Func<DownloadItem, DownloadOptions, CancellationToken, Task<string>> downloadAsync,
            Func<string, CancellationToken, Task<IPAddress[]>> resolveAddresses,
            HttpMessageHandler httpHandler)
        {
            if (downloader == null)
            {
                throw new ArgumentNullException("downloader");
            }

            if (string.IsNullOrWhiteSpace(cacheDirectory))
            {
                throw new ArgumentException("cacheDirectory is required", "cacheDirectory");
            }

            _cacheDirectory = cacheDirectory;
            _downloadAsync = downloadAsync;
            _resolveAddresses = resolveAddresses ?? ((host, token) => Dns.GetHostAddressesAsync(host));
            _httpHandler = httpHandler;
        }

        public async Task<WidgetFetchResult> FetchJsonAsync(
            string url,
            IDictionary<string, string> scalarExtract,
            IDictionary<string, WidgetListExtractDefinition> listExtract,
            IList<string> allowedHosts,
            int cacheSeconds,
            bool bypassCache,
            CancellationToken cancellationToken)
        {
            byte[] bytes = await FetchBytesAsync(url, allowedHosts, cacheSeconds, bypassCache, MaxJsonBytes, cancellationToken).ConfigureAwait(false);
            string text = Encoding.UTF8.GetString(bytes);
            JNode root = JNode.Parse(text);
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (scalarExtract != null)
            {
                foreach (KeyValuePair<string, string> pair in scalarExtract)
                {
                    values[pair.Key] = ExtractValue(root, pair.Value);
                }
            }

            var lists = new Dictionary<string, IList<IDictionary<string, string>>>(StringComparer.Ordinal);
            if (listExtract != null)
            {
                foreach (KeyValuePair<string, WidgetListExtractDefinition> pair in listExtract)
                {
                    lists[pair.Key] = ExtractList(root, pair.Value);
                }
            }

            return new WidgetFetchResult(values, lists);
        }

        public async Task<WidgetFetchResult> FetchTextAsync(
            string url,
            IDictionary<string, WidgetRegexExtractDefinition> regexExtract,
            IList<string> allowedHosts,
            int cacheSeconds,
            bool bypassCache,
            CancellationToken cancellationToken)
        {
            byte[] bytes = await FetchBytesAsync(url, allowedHosts, cacheSeconds, bypassCache, MaxTextBytes, cancellationToken).ConfigureAwait(false);
            string text = Encoding.UTF8.GetString(bytes);
            var values = await Task.Run(() => ExtractRegexFields(text, regexExtract, cancellationToken), cancellationToken).ConfigureAwait(false);
            return new WidgetFetchResult(values, null);
        }

        public Task<byte[]> FetchImageAsync(
            string url,
            IList<string> allowedHosts,
            int cacheSeconds,
            bool bypassCache,
            CancellationToken cancellationToken)
        {
            return FetchBytesAsync(url, allowedHosts, cacheSeconds, bypassCache, MaxImageBytes, cancellationToken);
        }

        public static string ResolveRelativeUrl(string baseUrl, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            Uri origin;
            if (value.StartsWith("/", StringComparison.Ordinal) && Uri.TryCreate(baseUrl, UriKind.Absolute, out origin))
            {
                return new Uri(origin, value).AbsoluteUri;
            }

            return value;
        }

        internal static IDictionary<string, string> ExtractRegexFields(
            string text,
            IDictionary<string, WidgetRegexExtractDefinition> regexExtract,
            CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (regexExtract == null)
            {
                return values;
            }

            TimeSpan timeout = TimeSpan.FromMilliseconds(RegexTimeoutMilliseconds);
            foreach (KeyValuePair<string, WidgetRegexExtractDefinition> pair in regexExtract)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WidgetRegexExtractDefinition rule = pair.Value;
                if (rule == null || string.IsNullOrEmpty(rule.Regex) || rule.Regex.Length > MaxRegexPatternLength)
                {
                    throw new ArgumentException("regex pattern is missing or exceeds 512 characters: " + pair.Key);
                }

                if (rule.Group < 0)
                {
                    throw new ArgumentException("regex group index cannot be negative: " + pair.Key);
                }

                var regex = new Regex(rule.Regex, RegexOptions.CultureInvariant, timeout);
                Match match = regex.Match(text ?? string.Empty);
                if (match.Success && rule.Group < match.Groups.Count)
                {
                    values[pair.Key] = match.Groups[rule.Group].Value.Trim();
                }
                else
                {
                    values[pair.Key] = string.Empty;
                }
            }

            return values;
        }

        internal static Uri ValidateUrl(string url, IList<string> allowedHosts)
        {
            if (string.IsNullOrEmpty(url) || url.Length > MaxUrlLength)
            {
                throw new UnauthorizedAccessException("Widget resource URL is empty or too long.");
            }

            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)
                || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                || uri.Port != 443
                || !string.IsNullOrEmpty(uri.UserInfo)
                || !string.IsNullOrEmpty(uri.Fragment)
                || string.IsNullOrEmpty(uri.Host))
            {
                throw new UnauthorizedAccessException("Widget resource URL must be an absolute HTTPS URL on port 443 without user info or fragment.");
            }

            string host = NormalizeHost(uri.Host);
            if (allowedHosts != null)
            {
                for (int i = 0; i < allowedHosts.Count; i++)
                {
                    string rule = NormalizeHost(allowedHosts[i]);
                    if (rule.Length == 0 || rule.StartsWith("*.", StringComparison.Ordinal) || rule.IndexOf(':') >= 0)
                    {
                        continue;
                    }

                    if (string.Equals(host, rule, StringComparison.Ordinal))
                    {
                        return uri;
                    }
                }
            }

            throw new UnauthorizedAccessException("Widget resource host is not declared in manifest hosts: " + host);
        }

        internal static bool IsPublicUnicast(IPAddress address)
        {
            if (address == null)
            {
                return false;
            }

            if (address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            byte[] bytes = address.GetAddressBytes();
            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                if (bytes[0] == 0 || bytes[0] == 10 || bytes[0] == 127 || bytes[0] >= 224)
                {
                    return false;
                }

                if (bytes[0] == 169 && bytes[1] == 254)
                {
                    return false;
                }

                if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                {
                    return false;
                }

                if (bytes[0] == 192 && (bytes[1] == 168 || (bytes[1] == 0 && bytes[2] == 0) || (bytes[1] == 0 && bytes[2] == 2)))
                {
                    return false;
                }

                if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127)
                {
                    return false;
                }

                if ((bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19 || (bytes[1] == 51 && bytes[2] == 100)))
                    || (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113))
                {
                    return false;
                }

                return true;
            }

            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6Loopback))
                {
                    return false;
                }

                if ((bytes[0] & 0xFE) == 0xFC
                    || (bytes[0] == 0xFE && ((bytes[1] & 0xC0) == 0x80 || (bytes[1] & 0xC0) == 0xC0))
                    || bytes[0] == 0xFF
                    || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8)
                    || (bytes[0] == 0x00 && bytes[1] == 0x64 && bytes[2] == 0xFF && bytes[3] == 0x9B))
                {
                    return false;
                }

                bool firstHalfZero = true;
                for (int i = 0; i < 8; i++)
                {
                    if (bytes[i] != 0)
                    {
                        firstHalfZero = false;
                        break;
                    }
                }

                if (firstHalfZero && ((bytes[8] == 0 && bytes[9] == 0 && bytes[10] == 0 && bytes[11] == 0)
                    || (bytes[8] == 0xFF && bytes[9] == 0xFF && bytes[10] == 0 && bytes[11] == 0)))
                {
                    return false;
                }

                if ((bytes[0] == 0x20 && bytes[1] == 0x02)
                    || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x00 && bytes[3] == 0x00))
                {
                    return false;
                }

                return true;
            }

            return false;
        }

        private async Task<byte[]> FetchBytesAsync(
            string url,
            IList<string> allowedHosts,
            int cacheSeconds,
            bool bypassCache,
            long maxBytes,
            CancellationToken cancellationToken)
        {
            int effectiveCacheSeconds = ClampCacheSeconds(cacheSeconds);
            string cachePath = GetCachePath(url, allowedHosts);
            Directory.CreateDirectory(_cacheDirectory);
            SemaphoreSlim gate = _gates.GetOrAdd(cachePath, key => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!bypassCache && IsCacheFresh(cachePath, effectiveCacheSeconds))
                {
                    byte[] cached = await ReadAllBytesAsync(cachePath, maxBytes, cancellationToken).ConfigureAwait(false);
                    if (cached.Length > 0)
                    {
                        return cached;
                    }
                }

                if (_downloadAsync != null)
                {
                    string tempPath = cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        var item = new DownloadItem
                        {
                            LocalPath = tempPath,
                            Size = -1,
                            UseMirror = false
                        };
                        item.Urls.Add(url);
                        await _downloadAsync(item, null, cancellationToken).ConfigureAwait(false);
                        byte[] downloaded = await ReadAllBytesAsync(tempPath, maxBytes, cancellationToken).ConfigureAwait(false);
                        ReplaceFile(tempPath, cachePath);
                        return downloaded;
                    }
                    finally
                    {
                        TryDelete(tempPath);
                    }
                }

                await DownloadRestrictedAsync(url, allowedHosts, cachePath, maxBytes, cancellationToken).ConfigureAwait(false);
                try
                {
                    return await ReadAllBytesAsync(cachePath, maxBytes, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    TryDelete(cachePath);
                    throw;
                }
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task DownloadRestrictedAsync(
            string url,
            IList<string> allowedHosts,
            string cachePath,
            long maxBytes,
            CancellationToken cancellationToken)
        {
            HttpMessageHandler handler = _httpHandler ?? new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseProxy = false
            };
            bool disposeHandler = _httpHandler == null;
            using (var client = new HttpClient(handler, disposeHandler) { Timeout = TimeSpan.FromSeconds(RequestTimeoutSeconds) })
            {
                Uri current = ValidateUrl(url, allowedHosts);
                for (int hop = 0; ; hop++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await ValidateResolvedAddressesAsync(current.Host, cancellationToken).ConfigureAwait(false);
                    using (var request = new HttpRequestMessage(HttpMethod.Get, current))
                    using (HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                    {
                        if (response.RequestMessage != null && response.RequestMessage.RequestUri != null)
                        {
                            ValidateUrl(response.RequestMessage.RequestUri.AbsoluteUri, allowedHosts);
                        }

                        int status = (int)response.StatusCode;
                        if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308)
                        {
                            if (response.Headers.Location == null || hop >= MaxRedirects)
                            {
                                throw new IOException("Widget resource redirect limit exceeded or missing location.");
                            }

                            Uri next = response.Headers.Location.IsAbsoluteUri
                                ? response.Headers.Location
                                : new Uri(current, response.Headers.Location);
                            current = ValidateUrl(next.AbsoluteUri, allowedHosts);
                            continue;
                        }

                        if (!response.IsSuccessStatusCode)
                        {
                            throw new IOException("Widget resource download failed with HTTP status " + status + ".");
                        }

                        if (response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength.Value > maxBytes)
                        {
                            throw new IOException("Widget resource exceeds size limit of " + maxBytes + " bytes.");
                        }

                        string tempPath = cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        try
                        {
                            using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                            {
                                long total = 0;
                                var buffer = new byte[81920];
                                while (true)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    int read = await input.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
                                    if (read <= 0)
                                    {
                                        break;
                                    }

                                    total += read;
                                    if (total > maxBytes)
                                    {
                                        throw new IOException("Widget resource exceeds size limit of " + maxBytes + " bytes.");
                                    }

                                    await output.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                                }

                                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                            }

                            ReplaceFile(tempPath, cachePath);
                            return;
                        }
                        finally
                        {
                            TryDelete(tempPath);
                        }
                    }
                }
            }
        }

        private async Task ValidateResolvedAddressesAsync(string host, CancellationToken cancellationToken)
        {
            IPAddress[] addresses = await _resolveAddresses(host, cancellationToken).ConfigureAwait(false);
            if (addresses == null || addresses.Length == 0 || addresses.Any(ip => !IsPublicUnicast(ip)))
            {
                throw new UnauthorizedAccessException("Widget resource host resolves to a private or reserved address: " + host);
            }
        }

        private string GetCachePath(string url, IList<string> allowedHosts)
        {
            Uri uri = ValidateUrl(url, allowedHosts);
            byte[] hash;
            using (var sha = SHA256.Create())
            {
                hash = sha.ComputeHash(Encoding.UTF8.GetBytes(uri.AbsoluteUri));
            }

            var builder = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash)
            {
                builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            }

            return Path.Combine(_cacheDirectory, builder.ToString());
        }

        private static string NormalizeHost(string host)
        {
            return (host ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
        }

        private static int ClampCacheSeconds(int cacheSeconds)
        {
            if (cacheSeconds < MinCacheSeconds)
            {
                return MinCacheSeconds;
            }

            return cacheSeconds > MaxCacheSeconds ? MaxCacheSeconds : cacheSeconds;
        }

        private static void ReplaceFile(string tempPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                File.Replace(tempPath, targetPath, null);
            }
            else
            {
                File.Move(tempPath, targetPath);
            }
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

        private static bool IsCacheFresh(string path, int cacheSeconds)
        {
            if (cacheSeconds <= 0 || !File.Exists(path))
            {
                return false;
            }

            var info = new FileInfo(path);
            if (info.Length <= 0)
            {
                return false;
            }

            return DateTime.UtcNow - info.LastWriteTimeUtc <= TimeSpan.FromSeconds(cacheSeconds);
        }

        private static async Task<byte[]> ReadAllBytesAsync(string path, long maxBytes, CancellationToken cancellationToken)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > maxBytes)
            {
                throw new IOException("Widget resource exceeds size limit of " + maxBytes + " bytes: " + path);
            }

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
            using (var buffer = new MemoryStream())
            {
                var chunk = new byte[81920];
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int read = await stream.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }

                    if (buffer.Length + read > maxBytes)
                    {
                        throw new IOException("Widget resource exceeds size limit of " + maxBytes + " bytes.");
                    }

                    buffer.Write(chunk, 0, read);
                }

                return buffer.ToArray();
            }
        }

        private static IList<IDictionary<string, string>> ExtractList(JNode root, WidgetListExtractDefinition definition)
        {
            var items = new List<IDictionary<string, string>>();
            if (root == null || definition == null || definition.Fields == null)
            {
                return items;
            }

            JNode target = string.IsNullOrWhiteSpace(definition.Path) ? root : Navigate(root, definition.Path);
            if (target == null || target.Type != JNodeType.Array)
            {
                return items;
            }

            int max = definition.MaxItems <= 0 ? MaxListItems : Math.Min(definition.MaxItems, MaxListItems);
            int count = Math.Min(target.Count, max);
            for (int i = 0; i < count; i++)
            {
                JNode element = target.Get(i);
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> field in definition.Fields)
                {
                    row[field.Key] = ExtractValue(element, field.Value);
                }

                items.Add(row);
            }

            return items;
        }

        private static string ExtractValue(JNode root, string expression)
        {
            JNode current = Navigate(root, expression);
            if (current == null)
            {
                return string.Empty;
            }

            switch (current.Type)
            {
                case JNodeType.String:
                    return current.AsString() ?? string.Empty;
                case JNodeType.Number:
                    return current.AsNumber().ToString("R", CultureInfo.InvariantCulture);
                case JNodeType.Bool:
                    return current.AsBool().ToString();
                default:
                    return string.Empty;
            }
        }

        private static JNode Navigate(JNode root, string expression)
        {
            if (root == null || string.IsNullOrWhiteSpace(expression))
            {
                return null;
            }

            JNode current = root;
            int pos = 0;
            while (pos < expression.Length)
            {
                if (expression[pos] == '.')
                {
                    pos++;
                    continue;
                }

                if (expression[pos] == '[')
                {
                    int close = expression.IndexOf(']', pos + 1);
                    if (close < 0 || current.Type != JNodeType.Array)
                    {
                        return null;
                    }

                    int index;
                    if (!int.TryParse(expression.Substring(pos + 1, close - pos - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out index)
                        || index < 0 || index >= current.Count)
                    {
                        return null;
                    }

                    current = current.Get(index);
                    pos = close + 1;
                }
                else
                {
                    int end = pos;
                    while (end < expression.Length && expression[end] != '.' && expression[end] != '[')
                    {
                        end++;
                    }

                    if (current.Type != JNodeType.Object)
                    {
                        return null;
                    }

                    current = current[expression.Substring(pos, end - pos)];
                    if (current == null)
                    {
                        return null;
                    }

                    pos = end;
                }

                if (current == null)
                {
                    return null;
                }
            }

            return current;
        }
    }
}
