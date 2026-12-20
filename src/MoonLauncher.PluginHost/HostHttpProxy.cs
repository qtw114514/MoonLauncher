#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.PluginHost;

internal sealed class HostHttpProxy : IDisposable
{
    public const int MaximumRequestBytes = 64 * 1024;
    public const int MaximumResponseBytes = 512 * 1024;
    public const int MaximumRedirects = 3;
    private const int MaximumConcurrency = 4;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private readonly string[] _allowedDomains;
    private readonly SemaphoreSlim _gate = new SemaphoreSlim(MaximumConcurrency, MaximumConcurrency);
    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

    public HostHttpProxy(IReadOnlyList<string> allowedDomains, HttpMessageHandler? testHandler = null,
        Func<string, CancellationToken, Task<IPAddress[]>>? testResolver = null)
    {
        _allowedDomains = allowedDomains.ToArray();
        _resolve = testResolver ?? ResolvePublicAsync;
        if (testHandler != null)
        {
            _client = new HttpClient(testHandler, false) { Timeout = RequestTimeout };
        }
        else
        {
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                Credentials = null,
                DefaultProxyCredentials = null,
                PreAuthenticate = false,
                UseProxy = false,
                Proxy = null,
                AutomaticDecompression = DecompressionMethods.None,
                ConnectTimeout = TimeSpan.FromSeconds(5),
                MaxResponseHeadersLength = 32,
                ConnectCallback = ConnectPublicAsync,
            };
            _client = new HttpClient(handler, true) { Timeout = RequestTimeout };
            _ownsClient = true;
        }
    }

    public async Task<JsonObject> SendAsync(JsonObject parameters, CancellationToken cancellationToken)
    {
        if (parameters["url"] is not JsonValue urlNode || !urlNode.TryGetValue(out string? urlText))
        {
            throw new RpcException(-32602, "host.http requires url");
        }

        string method = parameters["method"]?.GetValue<string>() ?? "GET";
        if (method != "GET" && method != "POST")
        {
            throw new RpcException(-32602, "host.http only allows GET and POST");
        }

        string body = parameters["body"]?.GetValue<string>() ?? string.Empty;
        if (method == "GET" && body.Length > 0)
        {
            throw new RpcException(-32602, "host.http GET cannot contain a body");
        }

        if (Encoding.UTF8.GetByteCount(body) > MaximumRequestBytes)
        {
            throw new RpcException(-32602, "host.http request body exceeds 64 KiB");
        }

        if (!await _gate.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false))
        {
            throw new RpcException(-32029, "host.http concurrency limit reached");
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            Uri current = ValidateTarget(urlText);
            for (int hop = 0; ; hop++)
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), current);
                request.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                request.Headers.TryAddWithoutValidation("User-Agent", "MoonLauncher-WidgetHost/1");
                if (method == "POST")
                {
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                }

                await ValidateResolvedAddressesAsync(current.Host, timeout.Token).ConfigureAwait(false);
                using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                int status = (int)response.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308 && response.Headers.Location != null)
                {
                    if (hop >= MaximumRedirects)
                    {
                        throw new RpcException(-32010, "host.http redirect limit exceeded");
                    }

                    string next = response.Headers.Location.IsAbsoluteUri
                        ? response.Headers.Location.AbsoluteUri
                        : new Uri(current, response.Headers.Location).AbsoluteUri;
                    current = ValidateTarget(next);
                    if (status is 301 or 302 or 303)
                    {
                        method = "GET";
                        body = string.Empty;
                    }

                    continue;
                }

                byte[] payload = await ReadBoundedAsync(response, timeout.Token).ConfigureAwait(false);
                string contentType = response.Content.Headers.ContentType?.ToString() ?? string.Empty;
                return new JsonObject
                {
                    ["status"] = status,
                    ["contentType"] = contentType,
                    ["bodyBase64"] = Convert.ToBase64String(payload),
                };
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RpcException(-32004, "host.http request timed out");
        }
        catch (HttpRequestException ex)
        {
            throw new RpcException(-32005, "host.http transport failed: " + ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    internal Uri ValidateTarget(string urlText)
    {
        if (!Uri.TryCreate(urlText, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.Port != 443
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Fragment)
            || string.IsNullOrEmpty(uri.Host)
            || !IsDomainAllowed(uri.Host))
        {
            throw new RpcException(-32007, "host.http target is not an authorized HTTPS endpoint on port 443");
        }

        return uri;
    }

    internal async Task ValidateResolvedAddressesAsync(string host, CancellationToken cancellationToken)
    {
        IPAddress[] addresses = await _resolve(host, cancellationToken).ConfigureAwait(false);
        if (addresses.Length == 0 || addresses.Any(ip => !IsPublicUnicast(ip)))
        {
            throw new RpcException(-32008, "host.http target resolves to a private or reserved address");
        }
    }

    internal bool IsDomainAllowed(string host)
    {
        string candidate = host.TrimEnd('.');
        foreach (string rule in _allowedDomains)
        {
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
            if (bytes[0] is 0 or 10 or 127 or >= 224)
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

            if ((bytes[0] & 0xFE) == 0xFC || (bytes[0] == 0xFE && (bytes[1] & 0xC0) is 0x80 or 0xC0)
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

            // Deprecated IPv4-compatible ::/96 and IPv4-translated ::ffff:0:0:0/96 embeddings.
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

    private async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > MaximumResponseBytes)
        {
            throw new RpcException(-32013, "host.http response exceeds 512 KiB");
        }

        using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > MaximumResponseBytes)
            {
                throw new RpcException(-32013, "host.http response exceeds 512 KiB");
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    private async Task<IPAddress[]> ResolvePublicAsync(string host, CancellationToken cancellationToken)
    {
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(host).WaitAsync(cancellationToken).ConfigureAwait(false);
        if (addresses.Length == 0 || addresses.Any(ip => !IsPublicUnicast(ip)))
        {
            throw new RpcException(-32008, "host.http target resolves to a private or reserved address");
        }

        return addresses;
    }

    internal static async ValueTask<Stream> ConnectPublicAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host).WaitAsync(cancellationToken).ConfigureAwait(false);
        if (addresses.Length == 0 || addresses.Any(ip => !IsPublicUnicast(ip)))
        {
            throw new HttpRequestException("target resolved to a non-public address");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
            if (socket.RemoteEndPoint is not IPEndPoint remote || !IsPublicUnicast(remote.Address))
            {
                throw new HttpRequestException("target connected to a non-public address");
            }

            return new NetworkStream(socket, true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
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
