using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.L1
{
    internal sealed class MainProcessHttpProxy : IDisposable
    {
        public const int MaximumRequestBytes = 64 * 1024;
        public const int MaximumResponseBytes = 512 * 1024;
        public const int MaximumRedirects = 4;
        private const int MaximumConcurrency = 4;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);
        private readonly string[] _allowedDomains;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(MaximumConcurrency, MaximumConcurrency);
        private readonly HttpClient _client;
        private readonly bool _ownsClient;
        private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

        public MainProcessHttpProxy(IEnumerable<string> allowedDomains, HttpMessageHandler testHandler = null,
            Func<string, CancellationToken, Task<IPAddress[]>> testResolver = null)
        {
            _allowedDomains = (allowedDomains ?? Enumerable.Empty<string>()).ToArray();
            _resolve = testResolver ?? ResolveAddressesAsync;
            if (testHandler != null)
            {
                _client = new HttpClient(testHandler, false) { Timeout = RequestTimeout };
            }
            else
            {
                var handler = new HttpClientHandler
                {
                    AllowAutoRedirect = false,
                    Credentials = null,
                    DefaultProxyCredentials = null,
                    PreAuthenticate = false,
                    UseProxy = false,
                    Proxy = null,
                    AutomaticDecompression = DecompressionMethods.None,
                };
                _client = new HttpClient(handler, true) { Timeout = RequestTimeout };
                _ownsClient = true;
            }
        }

        public async Task<string> HandleAsync(string method, string argumentsJson, CancellationToken cancellationToken)
        {
            if (method != "host.http")
            {
                throw new InvalidOperationException("unknown host method: " + method);
            }

            JNode parsed;
            try
            {
                parsed = JNode.Parse(argumentsJson ?? "null");
            }
            catch (Exception ex)
            {
                throw new ArgumentException("host.http arguments must be a JSON object", "argumentsJson", ex);
            }

            if (parsed == null || parsed.Type != JNodeType.Object)
            {
                throw new ArgumentException("host.http arguments must be a JSON object", "argumentsJson");
            }

            return await SendAsync(parsed, cancellationToken).ConfigureAwait(false);
        }

        public async Task<string> SendAsync(JNode parameters, CancellationToken cancellationToken)
        {
            JNode urlNode = parameters["url"];
            if (urlNode == null || urlNode.Type != JNodeType.String)
            {
                throw new ArgumentException("host.http requires url");
            }

            JNode methodNode = parameters["method"];
            string method = methodNode != null && methodNode.Type == JNodeType.String ? methodNode.AsString() : "GET";
            if (method != "GET" && method != "POST")
            {
                throw new ArgumentException("host.http only allows GET and POST");
            }

            JNode bodyNode = parameters["body"];
            string body = bodyNode != null && bodyNode.Type == JNodeType.String ? bodyNode.AsString() : string.Empty;
            if (method == "GET" && body.Length > 0)
            {
                throw new ArgumentException("host.http GET cannot contain a body");
            }

            if (Encoding.UTF8.GetByteCount(body) > MaximumRequestBytes)
            {
                throw new ArgumentException("host.http request body exceeds 64 KiB");
            }

            if (!await _gate.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException("host.http concurrency limit reached");
            }

            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(RequestTimeout);
                    Uri current = ValidateTarget(urlNode.AsString());
                    for (int hop = 0; ; hop++)
                    {
                        using (var request = new HttpRequestMessage(new HttpMethod(method), current))
                        {
                            request.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                            request.Headers.TryAddWithoutValidation("User-Agent", "MoonLauncher-WidgetHost/1");
                            if (method == "POST")
                            {
                                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                            }

                            await ValidateResolvedAddressesAsync(current.Host, timeout.Token).ConfigureAwait(false);
                            using (HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false))
                            {
                                int status = (int)response.StatusCode;
                                if ((status == 301 || status == 302 || status == 303 || status == 307 || status == 308)
                                    && response.Headers.Location != null)
                                {
                                    if (hop >= MaximumRedirects)
                                    {
                                        throw new InvalidOperationException("host.http redirect limit exceeded");
                                    }

                                    string next = response.Headers.Location.IsAbsoluteUri
                                        ? response.Headers.Location.AbsoluteUri
                                        : new Uri(current, response.Headers.Location).AbsoluteUri;
                                    current = ValidateTarget(next);
                                    if (status == 301 || status == 302 || status == 303)
                                    {
                                        method = "GET";
                                        body = string.Empty;
                                    }

                                    continue;
                                }

                                byte[] payload = await ReadBoundedAsync(response, timeout.Token).ConfigureAwait(false);
                                string contentType = response.Content.Headers.ContentType != null
                                    ? response.Content.Headers.ContentType.ToString()
                                    : string.Empty;
                                JNode result = JNode.CreateObject();
                                result["status"] = JNode.CreateNumber(status);
                                result["contentType"] = JNode.CreateString(contentType);
                                result["bodyBase64"] = JNode.CreateString(Convert.ToBase64String(payload));
                                return result.Serialize();
                            }
                        }
                    }
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        internal Uri ValidateTarget(string urlText)
        {
            Uri uri;
            if (!Uri.TryCreate(urlText, UriKind.Absolute, out uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || uri.Port != 443
                || !string.IsNullOrEmpty(uri.UserInfo)
                || !string.IsNullOrEmpty(uri.Fragment)
                || string.IsNullOrEmpty(uri.Host)
                || !IsDomainAllowed(uri.Host))
            {
                throw new InvalidOperationException("host.http target is not an authorized HTTPS endpoint on port 443");
            }

            return uri;
        }

        internal async Task ValidateResolvedAddressesAsync(string host, CancellationToken cancellationToken)
        {
            IPAddress[] addresses = await _resolve(host, cancellationToken).ConfigureAwait(false);
            if (addresses == null || addresses.Length == 0 || addresses.Any(ip => !IsPublicUnicast(ip)))
            {
                throw new InvalidOperationException("host.http target resolves to a private or reserved address");
            }
        }

        internal bool IsDomainAllowed(string host)
        {
            string candidate = host.TrimEnd('.');
            foreach (string rule in _allowedDomains)
            {
                if (string.IsNullOrEmpty(rule))
                {
                    continue;
                }

                if (rule.StartsWith("*.", StringComparison.Ordinal))
                {
                    string suffix = rule.Substring(1);
                    if (candidate.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && candidate.Length > suffix.Length)
                    {
                        return true;
                    }
                }
                else if (string.Equals(candidate, rule, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsPublicUnicast(IPAddress address)
        {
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

                if ((bytes[0] & 0xFE) == 0xFC || (bytes[0] == 0xFE && ((bytes[1] & 0xC0) == 0x80 || (bytes[1] & 0xC0) == 0xC0))
                    || bytes[0] == 0xFF || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8))
                {
                    return false;
                }

                if (bytes[0] == 0x00 && bytes[1] == 0x64 && bytes[2] == 0xFF && bytes[3] == 0x9B)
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

        private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            if (response.Content.Headers.ContentLength.HasValue
                && response.Content.Headers.ContentLength.Value > MaximumResponseBytes)
            {
                throw new InvalidOperationException("host.http response exceeds 512 KiB");
            }

            using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var output = new MemoryStream())
            {
                var buffer = new byte[8192];
                int total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > MaximumResponseBytes)
                    {
                        throw new InvalidOperationException("host.http response exceeds 512 KiB");
                    }

                    output.Write(buffer, 0, read);
                }

                return output.ToArray();
            }
        }

        private static Task<IPAddress[]> ResolveAddressesAsync(string host, CancellationToken cancellationToken)
        {
            return Dns.GetHostAddressesAsync(host);
        }

        public void Dispose()
        {
            if (_ownsClient)
            {
                _client.Dispose();
            }

            _gate.Dispose();
        }
    }
}
