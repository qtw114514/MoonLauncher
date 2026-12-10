using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Http
{
    public static class NetWatch
    {
        private static readonly TimeSpan ProbeInterval = TimeSpan.FromMilliseconds(1500);
        private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);
        public static readonly TimeSpan DefaultWaitTimeout = TimeSpan.FromSeconds(30);

        private static readonly string[] ProbeUrls =
        {
            "https://www.baidu.com",
            "https://www.microsoft.com",
        };

        private static readonly object ClientGate = new object();
        private static HttpClient _probeClient;
        private static string _probeClientMode;

        internal static Func<string, CancellationToken, Task<bool>> ProbeAsync = DefaultProbeAsync;
        internal static Func<string, SettingsStore, CancellationToken, Task<bool>> ProbeWithSettingsAsync;

        public static bool IsOffline(Exception ex)
        {
            bool insideHttpRequest = false;
            while (ex != null)
            {
                if (ex is HttpStatusException)
                {
                    return false;
                }

                if (ex is TimeoutException)
                {
                    return true;
                }

                var socket = ex as SocketException;
                if (socket != null)
                {
                    if (socket.SocketErrorCode == SocketError.HostNotFound || socket.SocketErrorCode == SocketError.NoData)
                    {
                        return false;
                    }

                    return true;
                }

                if (string.Equals(ex.GetType().FullName, "System.Net.NetStreamException", StringComparison.Ordinal))
                {
                    return true;
                }

                if (ex is HttpRequestException)
                {
                    insideHttpRequest = true;
                }
                else if (insideHttpRequest && ex is System.IO.IOException)
                {
                    return true;
                }

                ex = ex.InnerException;
            }

            return false;
        }

        public static Task WaitOnlineAsync(CancellationToken ct)
        {
            return WaitOnlineAsync(null, DefaultWaitTimeout, ct);
        }

        public static Task WaitOnlineAsync(Exception error, CancellationToken ct)
        {
            return WaitOnlineAsync(null, DefaultWaitTimeout, ct);
        }

        public static Func<Exception, CancellationToken, Task> CreateOfflineWait(SettingsStore settings)
        {
            return (error, ct) => WaitOnlineAsync(settings, DefaultWaitTimeout, ct);
        }

        public static async Task WaitOnlineAsync(SettingsStore settings, TimeSpan timeout, CancellationToken ct)
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                foreach (string url in ProbeUrls)
                {
                    bool online;
                    try
                    {
                        online = await InvokeProbeAsync(url, settings, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        online = false;
                    }

                    if (online)
                    {
                        return;
                    }

                    if (timeout > TimeSpan.Zero && elapsed.Elapsed >= timeout)
                    {
                        throw new TimeoutException("network probe timed out");
                    }
                }

                if (timeout > TimeSpan.Zero && elapsed.Elapsed >= timeout)
                {
                    throw new TimeoutException("network probe timed out");
                }

                TimeSpan delay = ProbeInterval;
                if (timeout > TimeSpan.Zero)
                {
                    TimeSpan remaining = timeout - elapsed.Elapsed;
                    if (remaining <= TimeSpan.Zero)
                    {
                        throw new TimeoutException("network probe timed out");
                    }

                    if (remaining < delay)
                    {
                        delay = remaining;
                    }
                }

                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
        }

        internal static HttpClient GetProbeClient(SettingsStore settings)
        {
            string mode = settings == null ? "system" : (settings.GetString("network.proxy", "system") ?? "system").Trim();
            if (mode.Length == 0)
            {
                mode = "system";
            }

            lock (ClientGate)
            {
                if (_probeClient == null || !string.Equals(_probeClientMode, mode, StringComparison.OrdinalIgnoreCase))
                {
                    HttpClient previous = _probeClient;
                    _probeClient = CreateProbeClient(settings);
                    _probeClientMode = mode;
                    if (previous != null)
                    {
                        previous.Dispose();
                    }
                }

                return _probeClient;
            }
        }

        internal static HttpClientHandler CreateProbeHandler(SettingsStore settings)
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false,
            };
            NetHttpClient.ApplyProxyMode(handler, settings);
            return handler;
        }

        private static Task<bool> InvokeProbeAsync(string url, SettingsStore settings, CancellationToken ct)
        {
            var customWithSettings = ProbeWithSettingsAsync;
            if (customWithSettings != null)
            {
                return customWithSettings(url, settings, ct);
            }

            if (ProbeAsync != DefaultProbeAsync)
            {
                return ProbeAsync(url, ct);
            }

            return DefaultProbeWithSettingsAsync(url, settings, ct);
        }

        private static Task<bool> DefaultProbeAsync(string url, CancellationToken ct)
        {
            return DefaultProbeWithSettingsAsync(url, null, ct);
        }

        private static async Task<bool> DefaultProbeWithSettingsAsync(string url, SettingsStore settings, CancellationToken ct)
        {
            HttpClient client = GetProbeClient(settings);
            using (var request = new HttpRequestMessage(HttpMethod.Head, url))
            using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                return true;
            }
        }

        private static HttpClient CreateProbeClient(SettingsStore settings)
        {
            var client = new HttpClient(CreateProbeHandler(settings));
            client.Timeout = ProbeTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(NetHttpClient.UserAgent);

            if ((ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) != SecurityProtocolType.Tls12)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }

            return client;
        }
    }
}
