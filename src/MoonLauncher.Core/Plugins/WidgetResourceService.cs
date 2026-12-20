using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
            _downloadAsync = downloadAsync ?? downloader.DownloadFileAsync;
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

                var item = new DownloadItem
                {
                    LocalPath = cachePath,
                    Size = -1,
                    UseMirror = true
                };
                item.Urls.Add(url);
                await _downloadAsync(item, null, cancellationToken).ConfigureAwait(false);
                return await ReadAllBytesAsync(cachePath, maxBytes, cancellationToken).ConfigureAwait(false);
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

        private static Uri ValidateUrl(string url, IList<string> allowedDomains)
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

            string host = uri.Host;
            if (allowedDomains != null)
            {
                foreach (string domain in allowedDomains)
                {
                    if (string.IsNullOrWhiteSpace(domain))
                    {
                        continue;
                    }

                    string rule = domain.Trim();
                    if (rule.StartsWith("*.", StringComparison.Ordinal))
                    {
                        string suffix = rule.Substring(1).ToLowerInvariant();
                        string lowerHost = host.ToLowerInvariant();
                        if (lowerHost.EndsWith(suffix, StringComparison.Ordinal) && lowerHost.Length > suffix.Length)
                        {
                            return uri;
                        }
                    }
                    else if (host.Equals(rule, StringComparison.OrdinalIgnoreCase)
                        || host.EndsWith("." + rule, StringComparison.OrdinalIgnoreCase))
                    {
                        return uri;
                    }
                }
            }

            throw new UnauthorizedAccessException("Widget resource host is not in allowedDomains: " + host);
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
