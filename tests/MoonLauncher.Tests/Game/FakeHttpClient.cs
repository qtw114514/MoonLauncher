using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Tests.Game
{
    internal sealed class FakeHttpClient : IHttpRawClient
    {
        public readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, byte[]> Blobs = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, JNode> PostResponses = new Dictionary<string, JNode>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> RequestedUrls = new List<string>();
        public readonly List<JNode> PostedBodies = new List<JNode>();
        public byte[] LastRawBody;
        public string LastRawContentType;
        public Dictionary<string, string> LastRawHeaders;
        public int OpenRangeDelayMilliseconds;
        public int MetadataDelayMilliseconds;
        public TaskCompletionSource<bool> MetadataStarted;
        public TaskCompletionSource<bool> FirstRangeStarted = null;
        public TaskCompletionSource<bool> FirstRangeRelease = null;
        public int MaxActiveRanges;
        private int _activeRanges;
        private int _rangeRequests;

        public async Task<JNode> GetJsonAsync(string url)
        {
            string text = await GetStringAsync(url).ConfigureAwait(false);
            return JNode.Parse(text);
        }

        public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return GetJsonAsync(url);
        }

        public Task<string> GetStringAsync(string url)
        {
            lock (RequestedUrls)
            {
                RequestedUrls.Add(url);
            }

            string text;
            return Texts.TryGetValue(url, out text)
                ? Task.FromResult(text)
                : Task.FromException<string>(new System.Net.Http.HttpRequestException("no fake text for " + url));
        }

        public Task<byte[]> GetBytesAsync(string url)
        {
            lock (RequestedUrls)
            {
                RequestedUrls.Add(url);
            }

            byte[] blob;
            return Blobs.TryGetValue(url, out blob)
                ? Task.FromResult(blob)
                : Task.FromException<byte[]>(new System.Net.Http.HttpRequestException("no fake blob for " + url));
        }

        public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return GetBytesAsync(url);
        }

        public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
        {
            byte[] blob;
            if (!Blobs.TryGetValue(url, out blob))
            {
                return Task.FromException(new System.Net.Http.HttpRequestException("no fake blob for " + url));
            }

            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, blob);
            if (progress != null)
            {
                progress.Report(blob.Length);
            }

            return Task.CompletedTask;
        }

        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
        {
            return GetJsonAsync(url);
        }

        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return GetJsonAsync(url);
        }

        public async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        {
            if (MetadataDelayMilliseconds <= 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return await GetStringAsync(url).ConfigureAwait(false);
            }

            lock (RequestedUrls)
            {
                RequestedUrls.Add(url);
            }

            if (MetadataStarted != null)
            {
                MetadataStarted.TrySetResult(true);
            }

            await Task.Delay(MetadataDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            string text;
            if (Texts.TryGetValue(url, out text))
            {
                return text;
            }

            throw new System.Net.Http.HttpRequestException("no fake text for " + url);
        }

        public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers)
        {
            lock (RequestedUrls)
            {
                RequestedUrls.Add(url);
                PostedBodies.Add(body);
            }

            JNode response;
            return PostResponses.TryGetValue(url, out response)
                ? Task.FromResult(response)
                : Task.FromException<JNode>(new System.Net.Http.HttpRequestException("no fake post for " + url));
        }

        public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return PostJsonAsync(url, body, headers);
        }

        public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
        {
            return Task.FromException<JNode>(new NotSupportedException());
        }

        public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return PostFormAsync(url, form, headers);
        }

        public async Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
        {
            lock (RequestedUrls)
            {
                RequestedUrls.Add(url);
            }

            int active = Interlocked.Increment(ref _activeRanges);
            int observed;
            do
            {
                observed = MaxActiveRanges;
            } while (active > observed && Interlocked.CompareExchange(ref MaxActiveRanges, active, observed) != observed);
            try
            {
                if (FirstRangeStarted != null && Interlocked.Increment(ref _rangeRequests) == 1)
                {
                    FirstRangeStarted.TrySetResult(true);
                    await FirstRangeRelease.Task;
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (OpenRangeDelayMilliseconds > 0)
                {
                    await Task.Delay(OpenRangeDelayMilliseconds, cancellationToken).ConfigureAwait(false);
                }

                byte[] blob;
                if (!Blobs.TryGetValue(url, out blob))
                {
                    throw new System.Net.Http.HttpRequestException("no fake blob for " + url);
                }

                long total = blob.LongLength;
                if (from >= total)
                {
                    return new RangeStreamResult(null, 416, total, true, "application/octet-stream");
                }

                long end = to < 0 || to >= total ? total - 1 : to;
                var slice = new byte[end - from + 1];
                Array.Copy(blob, from, slice, 0, slice.Length);
                return new RangeStreamResult(new MemoryStream(slice), 206, total, true, "application/octet-stream");
            }
            finally
            {
                Interlocked.Decrement(ref _activeRanges);
            }
        }

        public Task<JNode> SendRawAsync(string method, string url, string contentType, byte[] body, Dictionary<string, string> headers, CancellationToken cancellationToken)
        {
            lock (RequestedUrls)
            {
                RequestedUrls.Add(method + " " + url);
            }

            LastRawBody = body;
            LastRawContentType = contentType;
            LastRawHeaders = headers;

            JNode response;
            return PostResponses.TryGetValue(url, out response)
                ? Task.FromResult(response)
                : Task.FromResult(JNode.CreateObject());
        }
    }
}
