using System.Net.Http;

namespace MoonLauncher.Core.Http
{
    // Body 保留响应原文：调用方据此解析 OAuth error、XErr 这类结构化错误
    public sealed class HttpStatusException : HttpRequestException
    {
        public HttpStatusException(int status, string url, string body)
            : base("HTTP " + status + " for " + url)
        {
            Status = status;
            Body = body ?? string.Empty;
        }

        public int Status { get; private set; }

        public string Body { get; private set; }
    }
}
