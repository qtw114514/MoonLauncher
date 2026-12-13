using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Tests.Accounts
{
    internal sealed class FakeAccountHttp : IHttpClient
    {
        public readonly List<string> RequestedUrls = new List<string>();
        public readonly List<Dictionary<string, string>> PostedForms = new List<Dictionary<string, string>>();
        public readonly List<JNode> PostedJsons = new List<JNode>();
        public readonly List<Dictionary<string, string>> RequestedHeaders = new List<Dictionary<string, string>>();
        public Action<string> OnRequest { get; set; }

        private readonly Dictionary<string, Queue<object>> _responses =
            new Dictionary<string, Queue<object>>(StringComparer.OrdinalIgnoreCase);

        public void Enqueue(string url, string jsonBody)
        {
            EnqueueObject(url, jsonBody);
        }

        public void Enqueue(string url, HttpStatusException error)
        {
            EnqueueObject(url, error);
        }

        public void Enqueue(string url, Exception error)
        {
            EnqueueObject(url, error);
        }

        public Task<JNode> GetJsonAsync(string url)
        {
            return GetJsonAsync(url, null);
        }

        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
        {
            RequestedUrls.Add(url);
            RequestedHeaders.Add(headers);
            return Task.FromResult(Dequeue(url));
        }

        public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return GetJsonAsync(url);
        }

        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return GetJsonAsync(url, headers);
        }

        public Task<string> GetStringAsync(string url)
        {
            throw new NotSupportedException();
        }

        public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<byte[]> GetBytesAsync(string url)
        {
            throw new NotSupportedException();
        }

        public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
        {
            return GetBytesAsync(url);
        }

        public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers)
        {
            RequestedUrls.Add(url);
            PostedJsons.Add(body);
            return Task.FromResult(Dequeue(url));
        }

        public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return PostJsonAsync(url, body, headers);
        }

        public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
        {
            RequestedUrls.Add(url);
            PostedForms.Add(form);
            return Task.FromResult(Dequeue(url));
        }

        public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task<JNode> response = PostFormAsync(url, form, headers);
            cancellationToken.ThrowIfCancellationRequested();
            return response;
        }

        public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        private void EnqueueObject(string url, object response)
        {
            Queue<object> queue;
            if (!_responses.TryGetValue(url, out queue))
            {
                queue = new Queue<object>();
                _responses[url] = queue;
            }

            queue.Enqueue(response);
        }

        private JNode Dequeue(string url)
        {
            OnRequest?.Invoke(url);
            Queue<object> queue;
            object response;
            if (!_responses.TryGetValue(url, out queue) || queue.Count == 0)
            {
                throw new InvalidOperationException("no fake response queued for " + url);
            }

            response = queue.Dequeue();
            var error = response as Exception;
            if (error != null)
            {
                throw error;
            }

            return JNode.Parse((string)response);
        }
    }
}
