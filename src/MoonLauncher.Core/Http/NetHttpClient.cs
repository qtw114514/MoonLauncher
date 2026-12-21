using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Http
{
    public sealed class NetHttpClient : IHttpRawClient
    {
        public const string UserAgent = "MoonLauncher/0.2.0";
        public const int MaxJsonBytes = 8 * 1024 * 1024;
        public const int MaxTextBytes = 4 * 1024 * 1024;
        public const int MaxImageBytes = 8 * 1024 * 1024;
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

        private const int MinConnectionLimit = 128;
        private const int MaxAttempts = 3;
        private static readonly TimeSpan[] RetryDelays =
        {
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(2),
        };

        private readonly object _clientGate = new object();
        private readonly TimeSpan _timeout;
        private HttpClient _client;
        private HttpClient _postClient;
        private HttpClient _directClient;
        private string _clientMode;
        private string _postClientMode;
        private DateTime _directFallbackUntilUtc;
        private static readonly TimeSpan DirectFallbackCooldown = TimeSpan.FromMinutes(5);

        internal MoonLauncher.Core.Settings.Settings Settings { get; private set; }

        internal DateTime DirectFallbackUntilUtc
        {
            get { return _directFallbackUntilUtc; }
        }

        public NetHttpClient()
            : this(DefaultTimeout)
        {
        }

        public NetHttpClient(TimeSpan timeout)
            : this(timeout, null)
        {
        }

        public NetHttpClient(TimeSpan timeout, MoonLauncher.Core.Settings.Settings settings)
        {
            Settings = settings;
            _timeout = timeout;
            _clientMode = ProxyMode(settings);
            _postClientMode = _clientMode;
            _client = CreateClient(settings, false);
            _postClient = CreateClient(settings, true);

            if (ServicePointManager.DefaultConnectionLimit < MinConnectionLimit)
            {
                ServicePointManager.DefaultConnectionLimit = MinConnectionLimit;
            }

            if ((ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) != SecurityProtocolType.Tls12)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
        }

        private HttpClient GetClient(bool post)
        {
            string mode = ProxyMode(Settings);
            if (string.Equals(mode, "system", StringComparison.OrdinalIgnoreCase)
                && DateTime.UtcNow < _directFallbackUntilUtc)
            {
                return GetDirectClient();
            }

            lock (_clientGate)
            {
                if (post)
                {
                    if (!string.Equals(mode, _postClientMode, StringComparison.OrdinalIgnoreCase))
                    {
                        HttpClient previous = _postClient;
                        _postClient = CreateClient(Settings, true);
                        _postClientMode = mode;
                        previous.Dispose();
                    }

                    return _postClient;
                }

                if (!string.Equals(mode, _clientMode, StringComparison.OrdinalIgnoreCase))
                {
                    HttpClient previous = _client;
                    _client = CreateClient(Settings, false);
                    _clientMode = mode;
                    previous.Dispose();
                }

                return _client;
            }
        }

        private HttpClient CreateClient(MoonLauncher.Core.Settings.Settings settings, bool post)
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false,
                AllowAutoRedirect = !post,
            };
            ApplyProxyMode(handler, settings);
            var client = new HttpClient(handler);
            client.Timeout = _timeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            return client;
        }

        private HttpClient GetDirectClient()
        {
            lock (_clientGate)
            {
                if (_directClient == null)
                {
                    _directClient = new HttpClient(new HttpClientHandler
                    {
                        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                        UseCookies = false,
                        UseProxy = false,
                    })
                    {
                        Timeout = _timeout,
                    };
                    _directClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
                }

                return _directClient;
            }
        }

        private static string ProxyMode(MoonLauncher.Core.Settings.Settings settings)
        {
            string mode = settings == null ? "system" : settings.GetString("network.proxy", "system");
            return string.IsNullOrWhiteSpace(mode) ? "system" : mode.Trim();
        }

        internal static void ApplyProxyMode(HttpClientHandler handler, MoonLauncher.Core.Settings.Settings settings)
        {
            string mode = settings == null ? "system" : settings.GetString("network.proxy", "system");
            if (string.IsNullOrWhiteSpace(mode) || string.Equals(mode, "system", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(mode, "direct", StringComparison.OrdinalIgnoreCase))
            {
                handler.UseProxy = false;
                return;
            }

            Uri address;
            if (Uri.TryCreate(mode.Trim(), UriKind.Absolute, out address)
                && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps))
            {
                handler.Proxy = new WebProxy(address);
                handler.UseProxy = true;
            }
        }

        public Task<JNode> GetJsonAsync(string url)
        {
            return GetJsonAsync(url, CancellationToken.None);
        }

        public async Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken)
        {
            string text = await WithRetryAsync(
                () => GetStringOnceAsync(url, MaxJsonBytes, cancellationToken),
                cancellationToken).ConfigureAwait(false);
            return JNode.Parse(text);
        }

        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
        {
            return GetJsonAsync(url, headers, CancellationToken.None);
        }

        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            return WithRetryAsync(
                () => GetJsonOnceAsync(url, headers, cancellationToken),
                cancellationToken);
        }

        internal async Task<JNode> GetJsonOnceAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            string text = await SendForTextWithFallbackAsync(() =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Accept.ParseAdd("application/json");
                AddHeaders(request, headers);
                return request;
            }, true, MaxJsonBytes, cancellationToken, false).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : JNode.Parse(text);
        }

        public Task<string> GetStringAsync(string url)
        {
            return GetStringAsync(url, CancellationToken.None);
        }

        public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        {
            return WithRetryAsync(
                () => GetStringOnceAsync(url, cancellationToken),
                cancellationToken);
        }

        internal Task<string> GetStringOnceAsync(string url, CancellationToken cancellationToken)
        {
            return GetStringOnceAsync(url, MaxTextBytes, cancellationToken);
        }

        private Task<string> GetStringOnceAsync(string url, int maxBytes, CancellationToken cancellationToken)
        {
            return SendForTextWithFallbackAsync(
                () => new HttpRequestMessage(HttpMethod.Get, url), false, maxBytes, cancellationToken, false);
        }

        public Task<byte[]> GetBytesAsync(string url)
        {
            return GetBytesAsync(url, CancellationToken.None);
        }

        public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
        {
            return WithRetryAsync(
                () => GetBytesOnceAsync(url, cancellationToken),
                cancellationToken);
        }

        internal Task<byte[]> GetBytesOnceAsync(string url, CancellationToken cancellationToken)
        {
            return WithDirectFallbackAsync(client => GetBytesCoreAsync(url, client, cancellationToken));
        }

        private static async Task<byte[]> GetBytesCoreAsync(string url, HttpClient client, CancellationToken cancellationToken)
        {
            using (var response = await client.SendAsync(
                new HttpRequestMessage(HttpMethod.Get, url),
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false))
            {
                EnsureSuccess(response, url, null);
                return await ReadLimitedBytesAsync(response, MaxImageBytes, cancellationToken, false).ConfigureAwait(false);
            }
        }

        public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers)
        {
            return PostJsonAsync(url, body, headers, CancellationToken.None);
        }

        public async Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            string text = await SendForTextWithFallbackAsync(() =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(body.Serialize(), Encoding.UTF8, "application/json"),
                };
                request.Headers.Accept.ParseAdd("application/json");
                AddHeaders(request, headers);
                return request;
            }, true, MaxJsonBytes, cancellationToken, true).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : JNode.Parse(text);
        }

        public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
        {
            return PostFormAsync(url, form, headers, CancellationToken.None);
        }

        public async Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            string text = await SendForTextWithFallbackAsync(() =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new FormUrlEncodedContent(form ?? new Dictionary<string, string>()),
                };
                request.Headers.Accept.ParseAdd("application/json");
                AddHeaders(request, headers);
                return request;
            }, true, MaxJsonBytes, cancellationToken, true).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : JNode.Parse(text);
        }

        public async Task<JNode> SendRawAsync(string method, string url, string contentType, byte[] body, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            string text = await SendForTextWithFallbackAsync(() =>
            {
                var request = new HttpRequestMessage(new HttpMethod(method), url);
                if (body != null)
                {
                    var content = new ByteArrayContent(body);
                    content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
                    request.Content = content;
                }

                AddHeaders(request, headers);
                return request;
            }, true, MaxJsonBytes, cancellationToken, true).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : JNode.Parse(text);
        }

        public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
        {
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = fullPath + ".mltmp";
            return WithRetryAsync(async () =>
            {
                await WithDirectFallbackAsync(async client =>
                {
                    try
                    {
                        using (var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                        {
                            EnsureSuccessPlain(response, url);
                            using (var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (var target = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
                            {
                                var buffer = new byte[1 << 16];
                                long total = 0;
                                while (true)
                                {
                                    int read = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
                                    if (read <= 0)
                                    {
                                        break;
                                    }

                                    await target.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                                    total += read;
                                    if (progress != null)
                                    {
                                        progress.Report(total);
                                    }
                                }
                            }
                        }

                        MoveIntoPlace(tempPath, fullPath);
                    }
                    catch
                    {
                        TryDelete(tempPath);
                        throw;
                    }
                }).ConfigureAwait(false);
            }, cancellationToken);
        }

        public Task<Stream> OpenStreamAsync(string url, CancellationToken cancellationToken)
        {
            return WithDirectFallbackAsync(client => OpenStreamCoreAsync(url, cancellationToken, client));
        }

        private static async Task<Stream> OpenStreamCoreAsync(string url, CancellationToken cancellationToken, HttpClient client)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            HttpResponseMessage response = null;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    int status = (int)response.StatusCode;
                    throw new HttpStatusException(status, url, null);
                }

                Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                return new ResponseOwnedStream(stream, response, request);
            }
            catch
            {
                if (response != null)
                {
                    response.Dispose();
                }

                request.Dispose();
                throw;
            }
        }

        public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
        {
            return WithDirectFallbackAsync(client => OpenRangeStreamCoreAsync(url, from, to, cancellationToken, client));
        }

        private static async Task<RangeStreamResult> OpenRangeStreamCoreAsync(string url, long from, long to, CancellationToken cancellationToken, HttpClient client)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (from > 0 || to >= 0)
            {
                request.Headers.Range = new RangeHeaderValue(from, to < 0 ? (long?)null : to);
            }

            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                request.Dispose();
                throw;
            }

            int status = (int)response.StatusCode;
            if (status != 200 && status != 206 && status != 416)
            {
                string body = null;
                try
                {
                    body = DecodeText(response, await ReadLimitedBytesAsync(response, MaxTextBytes, cancellationToken, true).ConfigureAwait(false));
                }
                catch
                {
                }

                response.Dispose();
                request.Dispose();
                throw new HttpStatusException(status, url, body);
            }

            long totalLength = -1;
            ContentRangeHeaderValue contentRange = response.Content.Headers.ContentRange;
            if (contentRange != null && contentRange.Length.HasValue)
            {
                totalLength = contentRange.Length.Value;
            }
            else if (status == 200 && response.Content.Headers.ContentLength.HasValue)
            {
                totalLength = response.Content.Headers.ContentLength.Value;
            }

            bool acceptsRanges = status == 206 && totalLength > 0;
            if (!acceptsRanges)
            {
                foreach (string value in response.Headers.AcceptRanges)
                {
                    if (string.Equals(value, "bytes", StringComparison.OrdinalIgnoreCase))
                    {
                        acceptsRanges = true;
                        break;
                    }
                }
            }

            string contentType = null;
            if (response.Content.Headers.ContentType != null)
            {
                contentType = response.Content.Headers.ContentType.MediaType;
            }

            if (status == 416)
            {
                response.Dispose();
                request.Dispose();
                return new RangeStreamResult(null, status, totalLength, acceptsRanges, contentType);
            }

            if (status == 206 && (from > 0 || to >= 0))
            {
                long? rangeFrom = contentRange == null ? (long?)null : contentRange.From;
                long? rangeTo = contentRange == null ? (long?)null : contentRange.To;
                long contentLength = response.Content.Headers.ContentLength ?? -1;
                if (!rangeFrom.HasValue || rangeFrom.Value != from || rangeFrom.Value < 0
                    || (rangeTo.HasValue && (rangeTo.Value < rangeFrom.Value || (contentLength >= 0 && rangeTo.Value - rangeFrom.Value + 1 != contentLength))))
                {
                    response.Dispose();
                    request.Dispose();
                    throw new InvalidDataException("response Content-Range does not match requested range");
                }
            }

            string entityTag = response.Headers.ETag == null ? null : response.Headers.ETag.Tag;
            long? parsedFrom = contentRange == null ? (long?)null : contentRange.From;
            long? parsedTo = contentRange == null ? (long?)null : contentRange.To;
            Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return new RangeStreamResult(new ResponseOwnedStream(stream, response, request), status, totalLength, acceptsRanges, contentType, parsedFrom, parsedTo, entityTag);
        }

        private Task<string> SendForTextWithFallbackAsync(
            Func<HttpRequestMessage> requestFactory,
            bool detailedErrors,
            int maxBytes,
            CancellationToken cancellationToken,
            bool post)
        {
            return WithDirectFallbackAsync(client => SendForTextAsync(requestFactory(), detailedErrors, maxBytes, cancellationToken, client), post);
        }

        private async Task<T> WithDirectFallbackAsync<T>(Func<HttpClient, Task<T>> action, bool post = false)
        {
            try
            {
                return await action(GetClient(post)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ShouldRetryWithDirectConnection(ex))
            {
                _directFallbackUntilUtc = DateTime.UtcNow.Add(DirectFallbackCooldown);
                Log.Warn("system proxy request failed, retrying with direct connection: " + ex.Message);
                return await action(GetDirectClient()).ConfigureAwait(false);
            }
        }

        private async Task WithDirectFallbackAsync(Func<HttpClient, Task> action)
        {
            try
            {
                await action(GetClient(false)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ShouldRetryWithDirectConnection(ex))
            {
                _directFallbackUntilUtc = DateTime.UtcNow.Add(DirectFallbackCooldown);
                Log.Warn("system proxy request failed, retrying with direct connection: " + ex.Message);
                await action(GetDirectClient()).ConfigureAwait(false);
            }
        }

        internal bool ShouldRetryWithDirectConnection(Exception ex)
        {
            if (!string.Equals(ProxyMode(Settings), "system", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (IsTlsHandshakeFailure(ex)) return false;
            return Settings != null
                && Settings.GetBool("network.proxyAllowDirectFallback", false)
                && IsConnectionRefused(ex);
        }

        internal static bool IsConnectionRefused(Exception ex)
        {
            for (Exception current = ex; current != null; current = current.InnerException)
            {
                var socket = current as System.Net.Sockets.SocketException;
                if (socket != null && socket.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionRefused)
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsTlsHandshakeFailure(Exception ex)
        {
            for (Exception current = ex; current != null; current = current.InnerException)
            {
                if (current is AuthenticationException && current.InnerException is IOException)
                {
                    return true;
                }

                if (current is IOException
                    && (current.Message.IndexOf("unexpected EOF", StringComparison.OrdinalIgnoreCase) >= 0
                        || current.Message.IndexOf("response ended prematurely", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }
            }

            return false;
        }

        private async Task<string> SendForTextAsync(HttpRequestMessage request, bool detailedErrors, int maxBytes, CancellationToken cancellationToken, HttpClient client = null)
        {
            string url = request.RequestUri.ToString();
            using (request)
            using (var response = await (client ?? GetClient(false)).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    string errorBody = detailedErrors
                        ? DecodeText(response, await ReadLimitedBytesAsync(response, MaxTextBytes, cancellationToken, true).ConfigureAwait(false))
                        : null;
                    EnsureSuccess(response, url, errorBody);
                }

                byte[] bytes = await ReadLimitedBytesAsync(response, maxBytes, cancellationToken, false).ConfigureAwait(false);
                return DecodeText(response, bytes);
            }
        }

        private static async Task<byte[]> ReadLimitedBytesAsync(
            HttpResponseMessage response,
            int maxBytes,
            CancellationToken cancellationToken,
            bool truncate)
        {
            long? declared = response.Content.Headers.ContentLength;
            if (!truncate && declared.HasValue && declared.Value > maxBytes)
            {
                throw new InvalidDataException("response exceeds size limit of " + maxBytes + " bytes");
            }

            int initialCapacity = declared.HasValue && declared.Value > 0 && declared.Value <= maxBytes
                ? (int)declared.Value
                : 4096;
            using (Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var buffer = new MemoryStream(initialCapacity))
            {
                var chunk = new byte[16384];
                long total = 0;
                while (total <= maxBytes)
                {
                    int read;
                    try
                    {
                        read = await stream.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (IOException ex)
                    {
                        throw new HttpRequestException("failed to read response body", ex);
                    }

                    if (read <= 0)
                    {
                        break;
                    }

                    total += read;
                    if (total > maxBytes)
                    {
                        if (!truncate)
                        {
                            throw new InvalidDataException("response exceeds size limit of " + maxBytes + " bytes");
                        }

                        int keep = (int)(maxBytes - (total - read));
                        if (keep > 0)
                        {
                            buffer.Write(chunk, 0, keep);
                        }

                        break;
                    }

                    buffer.Write(chunk, 0, read);
                }

                return buffer.ToArray();
            }
        }

        private static string DecodeText(HttpResponseMessage response, byte[] bytes)
        {
            Encoding encoding = Encoding.UTF8;
            string charset = response.Content.Headers.ContentType == null
                ? null
                : response.Content.Headers.ContentType.CharSet;
            if (!string.IsNullOrWhiteSpace(charset))
            {
                try
                {
                    encoding = Encoding.GetEncoding(charset.Trim('"', '\''));
                }
                catch (ArgumentException)
                {
                }
            }

            using (var stream = new MemoryStream(bytes))
            using (var reader = new StreamReader(stream, encoding, true))
            {
                return reader.ReadToEnd();
            }
        }

        private static async Task<T> WithRetryAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return await action().ConfigureAwait(false);
                }
                catch (Exception ex) when (attempt < MaxAttempts && IsTransient(ex, cancellationToken))
                {
                    await Task.Delay(RetryDelays[attempt - 1], cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private static async Task WithRetryAsync(Func<Task> action, CancellationToken cancellationToken)
        {
            await WithRetryAsync(async () =>
            {
                await action().ConfigureAwait(false);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }

        private static bool IsTransient(Exception ex, CancellationToken cancellationToken)
        {
            if (ex is HttpStatusException || ex is OperationCanceledException)
            {
                return false;
            }

            return ex is IOException || ex is HttpRequestException;
        }

        private static void AddHeaders(HttpRequestMessage request, Dictionary<string, string> headers)
        {
            if (headers == null)
            {
                return;
            }

            foreach (var pair in headers)
            {
                request.Headers.TryAddWithoutValidation(pair.Key, pair.Value);
            }
        }

        private static void EnsureSuccess(HttpResponseMessage response, string url, string body)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpStatusException((int)response.StatusCode, url, body);
            }
        }

        private static void EnsureSuccessPlain(HttpResponseMessage response, string url)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpStatusException((int)response.StatusCode, url, null);
            }
        }

        private static void MoveIntoPlace(string tempPath, string fullPath)
        {
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            File.Move(tempPath, fullPath);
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

        private sealed class ResponseOwnedStream : Stream
        {
            private readonly Stream _inner;
            private readonly IDisposable _response;
            private readonly IDisposable _request;

            public ResponseOwnedStream(Stream inner, IDisposable response, IDisposable request)
            {
                _inner = inner;
                _response = response;
                _request = request;
            }

            public override bool CanRead
            {
                get { return _inner.CanRead; }
            }

            public override bool CanSeek
            {
                get { return _inner.CanSeek; }
            }

            public override bool CanWrite
            {
                get { return _inner.CanWrite; }
            }

            public override long Length
            {
                get { return _inner.Length; }
            }

            public override long Position
            {
                get { return _inner.Position; }
                set { _inner.Position = value; }
            }

            public override void Flush()
            {
                _inner.Flush();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                return _inner.Read(buffer, offset, count);
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return _inner.ReadAsync(buffer, offset, count, cancellationToken);
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                return _inner.Seek(offset, origin);
            }

            public override void SetLength(long value)
            {
                _inner.SetLength(value);
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                _inner.Write(buffer, offset, count);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _inner.Dispose();
                    _response.Dispose();
                    _request.Dispose();
                }

                base.Dispose(disposing);
            }
        }
    }
}
