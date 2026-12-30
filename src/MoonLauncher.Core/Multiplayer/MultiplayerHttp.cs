using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class MultiplayerHttpRequest
    {
        public string Method { get; set; }

        public string Url { get; set; }

        public JNode Body { get; set; }

        public Dictionary<string, string> Headers { get; set; }
    }

    public sealed class MultiplayerHttpResponse
    {
        public int StatusCode { get; set; }

        public string Body { get; set; }
    }

    public interface IMultiplayerHttpTransport
    {
        Task<MultiplayerHttpResponse> SendAsync(MultiplayerHttpRequest request, CancellationToken cancellationToken);
    }

    public sealed class NetMultiplayerHttpTransport : IMultiplayerHttpTransport, IDisposable
    {
        private readonly HttpClient _client;

        public NetMultiplayerHttpTransport()
        {
            _client = new HttpClient(new HttpClientHandler { UseCookies = false });
            _client.Timeout = TimeSpan.FromSeconds(30);
        }

        public async Task<MultiplayerHttpResponse> SendAsync(MultiplayerHttpRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }

            var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);
            if (request.Body != null)
            {
                message.Content = new StringContent(request.Body.Serialize(), Encoding.UTF8, "application/json");
            }
            else if (string.Equals(request.Method, "PUT", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(request.Method, "POST", StringComparison.OrdinalIgnoreCase))
            {
                message.Content = new ByteArrayContent(new byte[0]);
            }

            if (request.Headers != null)
            {
                foreach (var pair in request.Headers)
                {
                    message.Headers.TryAddWithoutValidation(pair.Key, pair.Value);
                }
            }

            using (message)
            using (var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false))
            {
                return new MultiplayerHttpResponse
                {
                    StatusCode = (int)response.StatusCode,
                    Body = await response.Content.ReadAsStringAsync().ConfigureAwait(false),
                };
            }
        }

        public void Dispose()
        {
            _client.Dispose();
        }
    }
}
