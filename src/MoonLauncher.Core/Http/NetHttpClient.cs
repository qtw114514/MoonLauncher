using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Http
{
    public sealed class NetHttpClient : IHttpClient
    {
        public const string UserAgent = "MoonLauncher/0.1.0";
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

        private readonly HttpClient _client;

        public NetHttpClient()
            : this(DefaultTimeout)
        {
        }

        public NetHttpClient(TimeSpan timeout)
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false,
            };
            _client = new HttpClient(handler);
            _client.Timeout = timeout;
            _client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

            // net48 默认跟随系统 TLS；老系统可能只剩 SSL3，兜底打开 1.2
            if ((ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) != SecurityProtocolType.Tls12)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
        }

        public async Task<JNode> GetJsonAsync(string url)
        {
            return JNode.Parse(await GetStringAsync(url).ConfigureAwait(false));
        }

        public async Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.ParseAdd("application/json");
            AddHeaders(request, headers);

            string text = await SendForTextAsync(request, true).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : JNode.Parse(text);
        }

        public Task<string> GetStringAsync(string url)
        {
            return SendForTextAsync(new HttpRequestMessage(HttpMethod.Get, url), false);
        }

        public async Task<byte[]> GetBytesAsync(string url)
        {
            using (var response = await _client.SendAsync(new HttpRequestMessage(HttpMethod.Get, url)).ConfigureAwait(false))
            {
                EnsureSuccess(response, url, null);
                return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }

        public async Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers)
        {
            var content = new StringContent(body.Serialize(), Encoding.UTF8, "application/json");
            var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            request.Headers.Accept.ParseAdd("application/json");
            AddHeaders(request, headers);

            string text = await SendForTextAsync(request, true).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : JNode.Parse(text);
        }

        public async Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
        {
            var content = new FormUrlEncodedContent(form ?? new Dictionary<string, string>());
            var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            request.Headers.Accept.ParseAdd("application/json");
            AddHeaders(request, headers);

            string text = await SendForTextAsync(request, true).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : JNode.Parse(text);
        }

        public async Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
        {
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = fullPath + ".mltmp";
            try
            {
                using (var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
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
        }

        // 竞速下载器默认的"开流"入口：拿到响应流即算这个源开始传输
        public async Task<Stream> OpenStreamAsync(string url, CancellationToken cancellationToken)
        {
            var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                int status = (int)response.StatusCode;
                response.Dispose();
                throw new HttpRequestException("HTTP " + status + " for " + url);
            }

            return await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        }

        // detailedErrors=false 保持既有行为（裸 HttpRequestException），老调用方与测试依赖这个类型
        private async Task<string> SendForTextAsync(HttpRequestMessage request, bool detailedErrors)
        {
            string url = request.RequestUri.ToString();
            using (request)
            using (var response = await _client.SendAsync(request).ConfigureAwait(false))
            {
                string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (detailedErrors)
                {
                    EnsureSuccess(response, url, text);
                }
                else
                {
                    EnsureSuccessPlain(response, url);
                }

                return text;
            }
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
                throw new HttpRequestException("HTTP " + (int)response.StatusCode + " for " + url);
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
    }
}
