using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public sealed class EasyTierSecurityTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-et-sec-" + Guid.NewGuid().ToString("N"));

        public EasyTierSecurityTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void DefaultOfficialReleaseHasPinnedSha256()
        {
            string url = EasyTierProtocolHelpers.BuildDefaultDownloadUrl(true, false, false, "x64");
            Assert.Equal("5d67089df8367bf449a1f60dd4edc4f67da5b88db20f92d69a0c2bcddd1e07c5", EasyTierProcessRuntime.ResolveOfficialSha256(url));
            Assert.Null(EasyTierProcessRuntime.ResolveOfficialSha256("https://example.com/easytier.zip"));
        }

        [Fact]
        public async Task CustomDownloadUrlWithoutSha256FailsBeforeDownloading()
        {
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            settings.Set(EasyTierProcessRuntime.DownloadUrlSettingKey, "https://example.com/easytier.zip");
            var http = new NeverHttp();
            var runtime = new EasyTierProcessRuntime(settings, new Downloader(http, null), Path.Combine(_dir, "bin"));

            await Assert.ThrowsAsync<MoonLauncher.Core.Multiplayer.MultiplayerException>(() => runtime.InstallAsync(CancellationToken.None));
            Assert.Equal(0, http.Calls);

            settings.Set(EasyTierProcessRuntime.DownloadSha256SettingKey, "invalid");
            await Assert.ThrowsAsync<MoonLauncher.Core.Multiplayer.MultiplayerException>(() => runtime.InstallAsync(CancellationToken.None));
            Assert.Equal(0, http.Calls);
        }

        private sealed class NeverHttp : IHttpClient
        {
            public int Calls;
            private Task<T> Fail<T>() { Calls++; return Task.FromException<T>(new InvalidOperationException("network must not be reached")); }
            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken) { return Fail<RangeStreamResult>(); }
            public Task<JNode> GetJsonAsync(string url) { return Fail<JNode>(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { return Fail<JNode>(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { return Fail<JNode>(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Fail<JNode>(); }
            public Task<string> GetStringAsync(string url) { return Fail<string>(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { return Fail<string>(); }
            public Task<byte[]> GetBytesAsync(string url) { return Fail<byte[]>(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { return Fail<byte[]>(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { Calls++; return Task.FromException(new InvalidOperationException("network must not be reached")); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { return Fail<JNode>(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Fail<JNode>(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { return Fail<JNode>(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Fail<JNode>(); }
        }
    }
}
