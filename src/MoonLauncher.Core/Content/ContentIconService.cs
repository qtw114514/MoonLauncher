using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Content
{
    // 图标 URL 可能重复出现在多行结果里；失败 URL 不重试
    public sealed class ContentIconService
    {
        private readonly object _sync = new object();
        private readonly IHttpClient _http;
        private readonly Dictionary<string, byte[]> _cache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly HashSet<string> _failed = new HashSet<string>(StringComparer.Ordinal);

        public ContentIconService(IHttpClient http)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
        }

        public async Task<byte[]> FetchAsync(string url, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(url))
            {
                return null;
            }

            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                byte[] cached;
                if (_cache.TryGetValue(url, out cached))
                {
                    return cached;
                }

                if (_failed.Contains(url))
                {
                    return null;
                }
            }

            byte[] bytes;
            try
            {
                bytes = await _http.GetBytesAsync(url).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                lock (_sync)
                {
                    _failed.Add(url);
                }

                return null;
            }

            if (bytes == null || bytes.Length == 0)
            {
                lock (_sync)
                {
                    _failed.Add(url);
                }

                return null;
            }

            lock (_sync)
            {
                _cache[url] = bytes;
            }

            return bytes;
        }
    }
}
