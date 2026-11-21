using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Multiplayer;

namespace MoonLauncher.Tests.Multiplayer
{
    internal sealed class FakeMultiplayerHttp : IMultiplayerHttpTransport
    {
        private readonly Queue<object> _responses = new Queue<object>();

        public List<MultiplayerHttpRequest> Requests { get; } = new List<MultiplayerHttpRequest>();

        public void Enqueue(int status, string body)
        {
            _responses.Enqueue(new MultiplayerHttpResponse { StatusCode = status, Body = body });
        }

        public void Enqueue(Exception error)
        {
            _responses.Enqueue(error);
        }

        public Task<MultiplayerHttpResponse> SendAsync(MultiplayerHttpRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("no fake response queued");
            }

            object response = _responses.Dequeue();
            var error = response as Exception;
            if (error != null)
            {
                throw error;
            }

            return Task.FromResult((MultiplayerHttpResponse)response);
        }
    }
}
