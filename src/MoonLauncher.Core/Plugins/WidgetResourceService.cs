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
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Plugins
{
    public sealed class WidgetResourceService : IWidgetResourceService
    {
        private const int MaxUrlLength = 2048;
        private const long MaxJsonBytes = 4L * 1024 * 1024;
        private const long MaxImageBytes = 16L * 1024 * 1024;

        private readonly string _cacheDirectory;
        private readonly Func<DownloadItem, DownloadOptions, CancellationToken, Task<string>> _downloadAsync;
        private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolveAddresses;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new ConcurrentDictionary<string, SemaphoreSlim>();

        public WidgetResourceService(Downloader downloader, string cacheDirectory)
            : this(downloader, cacheDirectory, null)
        {
        }

        internal WidgetResourceService(Downloader downloader, string cacheDirectory, Func<DownloadItem, DownloadOptions, CancellationToken, Task<string>> downloadAsync)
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
            _resolveAddresses = (host, token) => Dns.GetHostAddressesAsync(host);
        }

        internal WidgetResourceService(Downloader downloader, string cacheDirectory, Func<DownloadItem, DownloadOptions, CancellationToken, Task<string>> downloadAsync, Func<string, CancellationToken, Task<IPAddress[]>> resolveAddresses)
            : this(downloader, cacheDirectory, downloadAsync)
        {
            if (resolveAddresses != null)
            {
                _resolveAddresses = resolveAddresses;
            }
        }

        public async Task<IDictionary<string, string>> FetchFieldsAsync(string url, IDictionary<string, string> extract, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
        {
            if (extract == null)
            {
                throw new ArgumentNullException("extract");
            }

            byte[] bytes = await FetchBytesAsync(url, allowedDomains, cacheSeconds, MaxJsonBytes, cancellationToken).ConfigureAwait(false);
            string text = Encoding.UTF8.GetString(bytes);
            JNode root = JNode.Parse(text);
            var result = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> pair in extract)
            {
                string value = ExtractValue(root, pair.Value);
                if (value.StartsWith("/", StringComparison.Ordinal))
                {
                    value = new Uri(new Uri(url), value).AbsoluteUri;
                }

                result[pair.Key] = value;
            }

            return result;
        }

        public async Task<byte[]> FetchImageAsync(string url, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
        {
            return await FetchBytesAsync(url, allowedDomains, cacheSeconds, MaxImageBytes, cancellationToken).ConfigureAwait(false);
        }

        private async Task<byte[]> FetchBytesAsync(string url, IList<string> allowedDomains, int cacheSeconds, long maxBytes, CancellationToken cancellationToken)
        {
            string cachePath = GetCachePath(url, allowedDomains);
            Directory.CreateDirectory(_cacheDirectory);
            SemaphoreSlim gate = _gates.GetOrAdd(cachePath, key => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (IsCacheFresh(cachePath, cacheSeconds))
                {
                    byte[] cached = await ReadAllBytesAsync(cachePath, maxBytes, cancellationToken).ConfigureAwait(false);
                    if (cached.Length > 0)
                    {
                        return cached;
                    }
                }

                if (File.Exists(cachePath))
                {
                    File.Delete(cachePath);
                }

                if (_downloadAsync != null)
                {
                    var item = new DownloadItem
                    {
                        LocalPath = cachePath,
                        Size = -1,
                        UseMirror = true
                    };
                    item.Urls.Add(url);
                    await _downloadAsync(item, null, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await DownloadRestrictedAsync(url, allowedDomains, cachePath, maxBytes, cancellationToken).ConfigureAwait(false);
                }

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

        private string GetCachePath(string url, IList<string> allowedDomains)
        {
            Uri uri = ValidateUrl(url, allowedDomains);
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

        internal static Uri ValidateUrl(string url, IList<string> allowedDomains)
        {
            if (string.IsNullOrEmpty(url) || url.Length > MaxUrlLength)
            {
                throw new UnauthorizedAccessException("Widget resource URL is empty or too long.");
            }

            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)
                || (uri.Scheme != "http" && uri.Scheme != "https")
                || !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new UnauthorizedAccessException("Widget resource URL must be an absolute http or https URL without user info: " + url);
            }

            string host = NormalizeHost(uri.Host);
            int defaultPort = uri.Scheme == Uri.UriSchemeHttps ? 443 : 80;
            if (allowedDomains != null)
            {
                foreach (string domain in allowedDomains)
                {
                    if (string.IsNullOrWhiteSpace(domain))
                    {
                        continue;
                    }

                    string rule = domain.Trim();
                    int portSeparator = rule.LastIndexOf(':');
                    int? explicitPort = null;
                    if (portSeparator >= 0 && portSeparator < rule.Length - 1)
                    {
                        int parsedPort;
                        if (!int.TryParse(rule.Substring(portSeparator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out parsedPort)
                            || parsedPort < 1 || parsedPort > 65535)
                        {
                            continue;
                        }

                        explicitPort = parsedPort;
                        rule = rule.Substring(0, portSeparator);
                    }

                    bool hostMatches = false;
                    if (rule.StartsWith("*.", StringComparison.Ordinal))
                    {
                        string suffix = NormalizeHost(rule.Substring(2));
                        if (suffix.Length > 0)
                        {
                            string fullSuffix = "." + suffix;
                            hostMatches = host.EndsWith(fullSuffix, StringComparison.OrdinalIgnoreCase)
                                && host.Length > fullSuffix.Length;
                        }
                    }
                    else
                    {
                        string ruleHost = NormalizeHost(rule);
                        hostMatches = ruleHost.Length > 0 && host.Equals(ruleHost, StringComparison.OrdinalIgnoreCase);
                    }

                    if (hostMatches && uri.Port == (explicitPort.HasValue ? explicitPort.Value : defaultPort))
                    {
                        return uri;
                    }
                }
            }

            throw new UnauthorizedAccessException("Widget resource host is not in allowedDomains or port is not allowed: " + host);
        }

        private static string NormalizeHost(string host)
        {
            return (host ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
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

                if (bytes[0] == 192 && bytes[1] == 168)
                {
                    return false;
                }

                if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127)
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

                if ((bytes[0] & 0xFE) == 0xFC || (bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80) || bytes[0] == 0xFF)
                {
                    return false;
                }

                return true;
            }

            return false;
        }

        private async Task ValidateResolvedAddressesAsync(string host, CancellationToken cancellationToken)
        {
            IPAddress[] addresses = await _resolveAddresses(host, cancellationToken).ConfigureAwait(false);
            if (addresses == null || addresses.Length == 0 || addresses.Any(ip => !IsPublicUnicast(ip)))
            {
                throw new UnauthorizedAccessException("Widget resource host resolves to a private or reserved address: " + host);
            }
        }

        private async Task DownloadRestrictedAsync(string url, IList<string> allowedDomains, string cachePath, long maxBytes, CancellationToken cancellationToken)
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseProxy = false
            };
            using (var client = new HttpClient(handler, true) { Timeout = TimeSpan.FromSeconds(30) })
            {
                const int maxRedirects = 4;
                Uri current = ValidateUrl(url, allowedDomains);
                for (int hop = 0; ; hop++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await ValidateResolvedAddressesAsync(current.Host, cancellationToken).ConfigureAwait(false);
                    using (var request = new HttpRequestMessage(HttpMethod.Get, current))
                    using (HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                    {
                        if (response.RequestMessage != null && response.RequestMessage.RequestUri != null)
                        {
                            ValidateUrl(response.RequestMessage.RequestUri.AbsoluteUri, allowedDomains);
                        }

                        int status = (int)response.StatusCode;
                        if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308)
                        {
                            if (response.Headers.Location == null || hop >= maxRedirects)
                            {
                                throw new IOException("Widget resource redirect limit exceeded or missing location.");
                            }

                            Uri next = response.Headers.Location.IsAbsoluteUri
                                ? response.Headers.Location
                                : new Uri(current, response.Headers.Location);
                            current = ValidateUrl(next.AbsoluteUri, allowedDomains);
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

                            TryDelete(cachePath);
                            File.Move(tempPath, cachePath);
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

        private static string ExtractValue(JNode root, string expression)
        {
            if (root == null || string.IsNullOrWhiteSpace(expression))
            {
                return string.Empty;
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
                        return string.Empty;
                    }

                    int index;
                    if (!int.TryParse(expression.Substring(pos + 1, close - pos - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out index)
                        || index < 0 || index >= current.Count)
                    {
                        return string.Empty;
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
                        return string.Empty;
                    }

                    current = current[expression.Substring(pos, end - pos)];
                    if (current == null)
                    {
                        return string.Empty;
                    }

                    pos = end;
                }

                if (current == null)
                {
                    return string.Empty;
                }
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
    }
}
