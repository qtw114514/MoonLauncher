using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Http
{
    public interface IHttpClient
    {
        // 请求 [from, to]（含），to=-1 表示到末尾；200/206/416 原样返回，其余非 2xx 抛 HttpStatusException
        Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken);

        Task<JNode> GetJsonAsync(string url);
        Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken);

        // 非 2xx 抛 HttpStatusException（Body 为响应原文）
        Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers);
        Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken);
        Task<string> GetStringAsync(string url);
        Task<string> GetStringAsync(string url, CancellationToken cancellationToken);
        Task<byte[]> GetBytesAsync(string url);
        Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken);
        Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken);

        // 非 2xx 抛 HttpStatusException（Body 为响应原文）
        Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers);
        Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken);

        // application/x-www-form-urlencoded；非 2xx 抛 HttpStatusException（Body 为响应原文）
        Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers);
        Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken);
    }
}
