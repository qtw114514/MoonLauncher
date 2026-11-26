using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Http
{
    // 断网判定与等待恢复
    public static class NetWatch
    {
        // 1.5s 探测间隔与百度/微软探测目标；超时压到 3s 让一轮探测不拖太久
        private static readonly TimeSpan ProbeInterval = TimeSpan.FromMilliseconds(1500);
        private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

        private static readonly string[] ProbeUrls =
        {
            "https://www.baidu.com",
            "https://www.microsoft.com",
        };

        private static readonly HttpClient ProbeClient = CreateProbeClient();

        // 测试可替换；返回是否探通
        internal static Func<string, CancellationToken, Task<bool>> ProbeAsync = DefaultProbeAsync;

        public static bool IsOffline(Exception ex)
        {
            bool insideHttpRequest = false;
            while (ex != null)
            {
                // HTTP 状态码错误是服务器应答，不算断网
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
                    // DNS 解析失败是「这个源不存在」，不是断网；等网络恢复等不来它，应换下一候选
                    if (socket.SocketErrorCode == SocketError.HostNotFound || socket.SocketErrorCode == SocketError.NoData)
                    {
                        return false;
                    }

                    return true;
                }

                // net48 的网络流内部异常，类型不可见只能按名匹配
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

        public static async Task WaitOnlineAsync(CancellationToken ct)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                foreach (string url in ProbeUrls)
                {
                    bool online;
                    try
                    {
                        online = await ProbeAsync(url, ct).ConfigureAwait(false);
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
                }

                await Task.Delay(ProbeInterval, ct).ConfigureAwait(false);
            }
        }

        // 签名对齐 DownloadOptions.OfflineWait，可直接以方法组传入
        public static Task WaitOnlineAsync(Exception error, CancellationToken ct)
        {
            return WaitOnlineAsync(ct);
        }

        private static async Task<bool> DefaultProbeAsync(string url, CancellationToken ct)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Head, url))
            using (var response = await ProbeClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                // 拿到任何状态码都说明网络可达
                return true;
            }
        }

        private static HttpClient CreateProbeClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false,
            };
            var client = new HttpClient(handler);
            client.Timeout = ProbeTimeout;
            client.DefaultRequestHeaders.UserAgent.ParseAdd(NetHttpClient.UserAgent);

            // 同 NetHttpClient：老系统可能只剩 SSL3，兜底打开 1.2
            if ((ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) != SecurityProtocolType.Tls12)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }

            return client;
        }
    }
}
