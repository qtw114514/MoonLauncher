using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Http
{
    public interface IHttpRawClient : IHttpClient
    {
        Task<JNode> SendRawAsync(string method, string url, string contentType, byte[] body, Dictionary<string, string> headers, CancellationToken cancellationToken);
    }
}
