using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Tests.Updates
{
    internal static class UpdateTestData
    {
        private static readonly Lazy<KeyPair> Keys = new Lazy<KeyPair>(CreateKeys);

        public static string PrivateKey => Keys.Value.Private;
        public static string PublicKey => Keys.Value.Public;
        public static string Fingerprint => FeedSignature.Fingerprint(PublicKey);

        public static UpdateFeed Feed(string version = "1.2.0", string channel = "stable", long revision = 1)
        {
            var feed = new UpdateFeed
            {
                Channel = channel,
                Revision = revision,
                Updated = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                Notes = "notes",
            };
            feed.Artifacts.Add(Artifact(version));
            return feed;
        }

        public static UpdateArtifact Artifact(string version = "1.2.0")
        {
            return new UpdateArtifact
            {
                Os = "windows",
                Arch = "x64",
                Ui = "wpf",
                Version = version,
                Package = "exe",
                Size = 3,
                Sha256 = FeedSignature.Hex(new byte[32]),
                Urls = new List<string> { "https://one.example/app.exe" },
            };
        }

        public static string Envelope(UpdateFeed feed, string privateKey = null)
        {
            return FeedCodec.CreateSignedEnvelope(feed, new[] { privateKey ?? PrivateKey });
        }

        public static UpdatePublicKey TrustedKey()
        {
            return new UpdatePublicKey(Fingerprint, PublicKey);
        }

        private static KeyPair CreateKeys()
        {
            string publicKey;
            return new KeyPair { Private = FeedSignature.CreateKeyPair(2048, out publicKey), Public = publicKey };
        }

        private sealed class KeyPair
        {
            public string Private { get; set; }
            public string Public { get; set; }
        }
    }

    internal sealed class MemoryTrustedKeys : ITrustedKeyStore
    {
        public IList<UpdatePublicKey> Keys { get; } = new List<UpdatePublicKey>();
        public IList<UpdatePublicKey> GetTrustedKeys() => new List<UpdatePublicKey>(Keys);
    }

    internal sealed class UpdateHttp : IHttpClient
    {
        public Dictionary<string, string> Texts { get; } = new Dictionary<string, string>();
        public Dictionary<string, byte[]> Blobs { get; } = new Dictionary<string, byte[]>();
        public List<string> Requests { get; } = new List<string>();
        public Func<string, Task<string>> TextHandler { get; set; }
        public Func<string, CancellationToken, Task<string>> TextHandlerWithToken { get; set; }

        public Task<string> GetStringAsync(string url)
        {
            return GetStringAsync(url, CancellationToken.None);
        }

        public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        {
            lock (Requests) Requests.Add(url);
            if (TextHandlerWithToken != null) return TextHandlerWithToken(url, cancellationToken);
            if (TextHandler != null) return TextHandler(url);
            return Texts.TryGetValue(url, out string text)
                ? Task.FromResult(text)
                : Task.FromException<string>(new HttpRequestException("offline"));
        }

        public async Task<JNode> GetJsonAsync(string url) => JNode.Parse(await GetStringAsync(url));
        public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) => GetJsonAsync(url);
        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) => GetJsonAsync(url);
        public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) => GetJsonAsync(url);
        public Task<byte[]> GetBytesAsync(string url) => Task.FromResult(Blobs[url]);
        public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) => GetBytesAsync(url);

        public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
        {
            if (!Blobs.TryGetValue(url, out byte[] bytes)) return Task.FromException(new HttpRequestException("offline"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllBytes(path, bytes);
            progress?.Report(bytes.Length);
            return Task.CompletedTask;
        }

        public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) => throw new NotSupportedException();
        public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) => throw new NotSupportedException();
        public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
        {
            lock (Requests) Requests.Add(url);
            if (!Blobs.TryGetValue(url, out byte[] bytes)) return Task.FromException<RangeStreamResult>(new HttpRequestException("offline"));
            long total = bytes.LongLength;
            if (from >= total) return Task.FromResult(new RangeStreamResult(null, 416, total, true, "application/octet-stream"));
            long end = to < 0 || to >= total ? total - 1 : to;
            var slice = new byte[end - from + 1];
            Array.Copy(bytes, from, slice, 0, slice.Length);
            return Task.FromResult(new RangeStreamResult(new MemoryStream(slice), 206, total, true, "application/octet-stream"));
        }
    }
}
