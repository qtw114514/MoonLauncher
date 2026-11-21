using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Http
{
    public interface IHttpClient
    {
        Task<JNode> GetJsonAsync(string url);

        // 非 2xx 抛 HttpStatusException（Body 为响应原文）
        Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers);
        Task<string> GetStringAsync(string url);
        Task<byte[]> GetBytesAsync(string url);
        Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken);

        // 非 2xx 抛 HttpStatusException（Body 为响应原文）
        Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers);

        // application/x-www-form-urlencoded；非 2xx 抛 HttpStatusException（Body 为响应原文）
        Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers);
    }
}
