using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using LauncherSettings = MoonLauncher.Core.Settings.Settings;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.Plugins.Packaging;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class L1HostBridgeAndLifecycleTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-l1-bridge-" + Guid.NewGuid().ToString("N"));

        public L1HostBridgeAndLifecycleTests()
        {
            Directory.CreateDirectory(_directory);
        }

        [Theory]
        [InlineData("https://evil.example.com/")]
        [InlineData("http://api.example.com/")]
        [InlineData("https://api.example.com:8443/")]
        [InlineData("https://user:pw@api.example.com/")]
        [InlineData("https://api.example.com.evil.com/")]
        public async Task HttpProxyRejectsUnauthorizedOrNonHttpsTargets(string url)
        {
            using var proxy = new MainProcessHttpProxy(new[] { "api.example.com" }, new StubHandler(_ => JsonResponse("{}")), PublicDns);
            await Assert.ThrowsAsync<InvalidOperationException>(() => proxy.HandleAsync("host.http", "{\"url\":\"" + url + "\"}", CancellationToken.None));
        }

        [Theory]
        [InlineData("127.0.0.1")]
        [InlineData("10.0.0.5")]
        [InlineData("192.168.1.10")]
        [InlineData("169.254.169.254")]
        [InlineData("100.64.0.1")]
        [InlineData("::1")]
        [InlineData("fe80::1")]
        public async Task HttpProxyRejectsNonPublicResolvedAddresses(string ip)
        {
            using var proxy = new MainProcessHttpProxy(new[] { "api.example.com" }, new StubHandler(_ => JsonResponse("{}")),
                (_, _) => Task.FromResult(new[] { IPAddress.Parse(ip) }));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                proxy.HandleAsync("host.http", "{\"url\":\"https://api.example.com/data\"}", CancellationToken.None));
        }

        [Fact]
        public async Task HttpProxyReturnsContractFieldsAndRejectsUnknownHostMethod()
        {
            using var proxy = new MainProcessHttpProxy(new[] { "*.example.com" }, new StubHandler(_ => JsonResponse("{\"ok\":1}")), PublicDns);
            string result = await proxy.HandleAsync("host.http", "{\"url\":\"https://sub.example.com/data\"}", CancellationToken.None);
            JNode parsed = JNode.Parse(result);
            Assert.Equal(200, (int)parsed["status"].AsNumber());
            Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"ok\":1}")), parsed["bodyBase64"].AsString());
            Assert.False(string.IsNullOrEmpty(parsed["contentType"].AsString()));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                proxy.HandleAsync("host.shell", "{}", CancellationToken.None));
        }

        [Fact]
        public async Task ReverseHostRequestInvokesHandlerAndWritesResultFrameWithoutPendingMatch()
        {
            L1PluginManifest manifest = L1ManifestParser.Parse(
                "{\"schema\":1,\"id\":\"bridge\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"p.dll\",\"sha256\":\"" + new string('0', 64) + "\"}");
            using var process = new L1PluginProcess(manifest, Path.Combine(_directory, "p.dll"), new PluginHostOptions("host.dll"));
            string seenMethod = null;
            string seenArgs = null;
            process.HostRequestHandler = (m, args, ct) =>
            {
                seenMethod = m;
                seenArgs = args;
                return Task.FromResult("{\"status\":200}");
            };

            byte[] written = null;
            JNode request = BuildReverseRequest(42, "host.request", "host.http", "{\"url\":\"https://a.example.com\"}");
            await process.HandleReverseRequestAsync(request, (bytes, ct) =>
            {
                written = bytes;
                return Task.CompletedTask;
            });

            Assert.Equal("host.http", seenMethod);
            Assert.Equal("{\"url\":\"https://a.example.com\"}", seenArgs);
            JNode response = JNode.Parse(Encoding.UTF8.GetString(written));
            Assert.Equal(42, (int)response["id"].AsNumber());
            Assert.Null(response["method"]);
            Assert.Equal("{\"status\":200}", response["result"]["resultJson"].AsString());

            written = null;
            JNode unknown = BuildReverseRequest(43, "host.request", "host.shell", "{}");
            await process.HandleReverseRequestAsync(unknown, (bytes, ct) =>
            {
                written = bytes;
                return Task.CompletedTask;
            });
            JNode unknownResponse = JNode.Parse(Encoding.UTF8.GetString(written));
            Assert.Equal(-32601, (int)unknownResponse["error"]["code"].AsNumber());

            process.HostRequestHandler = (_, _, _) => throw new InvalidOperationException("boom");
            written = null;
            await process.HandleReverseRequestAsync(BuildReverseRequest(44, "host.request", "host.http", "{}"), (bytes, ct) =>
            {
                written = bytes;
                return Task.CompletedTask;
            });
            JNode failureResponse = JNode.Parse(Encoding.UTF8.GetString(written));
            Assert.Equal(-32603, (int)failureResponse["error"]["code"].AsNumber());
        }

        [Fact]
        public void HostPathResolutionPrefersEnvironmentThenConfiguredSetting()
        {
            string envHost = Path.Combine(_directory, "env-host.dll");
            string settingsHost = Path.Combine(_directory, "configured-host.dll");
            File.WriteAllText(envHost, "placeholder");
            File.WriteAllText(settingsHost, "placeholder");
            using var settings = new LauncherSettings(Path.Combine(_directory, "paths.json"));
            settings.Set("plugins.l1HostPath", settingsHost);
            string previous = Environment.GetEnvironmentVariable("MOONLAUNCHER_PLUGIN_HOST");
            try
            {
                Environment.SetEnvironmentVariable("MOONLAUNCHER_PLUGIN_HOST", envHost);
                Assert.Equal(envHost, PluginHostOptions.ResolveDefaultHostPath(settings));

                Environment.SetEnvironmentVariable("MOONLAUNCHER_PLUGIN_HOST", null);
                Assert.Equal(settingsHost, PluginHostOptions.ResolveDefaultHostPath(settings));
            }
            finally
            {
                Environment.SetEnvironmentVariable("MOONLAUNCHER_PLUGIN_HOST", previous);
            }
        }

        [Theory]
        [InlineData("https://example.com/host.zip", "")]
        [InlineData("http://example.com/host.zip", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
        [InlineData("https://example.com/host.zip", "not-hex")]
        public async Task InvalidRuntimeDownloadConfigurationIsRejectedWithLocalizedMessage(string url, string sha)
        {
            using var settings = new LauncherSettings(Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("plugins.pluginHostDownloadUrl", url);
            settings.Set("plugins.pluginHostDownloadSha256", sha);
            var downloader = new PluginHostRuntimeDownloader(settings, Path.Combine(_directory, "runtime-cache"));
            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                downloader.DownloadConfiguredAsync(CancellationToken.None));
            Assert.Equal(L.Widgets.ErrorRuntimeMissing, error.Message);
        }

        [Fact]
        public async Task DisabledCompiledL1InvokeThrowsDisabledErrorBeforeStartingProcessAndUninstallCleansGrants()
        {
            string packageDir = Path.Combine(FindRoot(), "plugins", "l1-widget-template", "package");
            string mlp = Path.Combine(_directory, "counter.mlp");
            using RSA rsa = RSA.Create(2048);
            var settings = new LauncherSettings(Path.Combine(_directory, "lifecycle-settings.json"));
            var manager = new WidgetManager(Path.Combine(_directory, "installed"), settings);
            manager.Packages.AddTrustedKey("bridge-test", rsa);
            MlpPackageBuilder.Pack(packageDir, mlp, rsa, "bridge-test");
            await manager.InstallAsync(mlp, CancellationToken.None);

            settings.Set("plugins.sample-l1-counter.0.9.0.grantedDomains", "example.com");
            settings.SaveNow();
            await manager.SetEnabledAsync("sample-l1-counter", "sample-widget", false, CancellationToken.None);

            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                manager.InvokeL1Async("sample-l1-counter", "sample-widget", "increment", "null", CancellationToken.None));
            Assert.Equal(L.Widgets.ErrorPluginDisabled, error.Message);

            await manager.UninstallAsync("sample-l1-counter", CancellationToken.None);
            Assert.Null(settings.GetNode("plugins.sample-l1-counter.0.9.0.grantedDomains"));
            Assert.Null(settings.GetNode("plugins.sample-l1-counter.1.0.0.grantedDomains"));
            Assert.Null(settings.GetNode("plugins.sample-l1-counter.activeVersion"));
            manager.Dispose();
        }

        private static JNode BuildReverseRequest(long id, string outerMethod, string innerMethod, string argumentsJson)
        {
            var root = JNode.CreateObject();
            root["jsonrpc"] = JNode.CreateString("2.0");
            root["id"] = JNode.CreateNumber(id);
            root["method"] = JNode.CreateString(outerMethod);
            var parameters = JNode.CreateObject();
            parameters["method"] = JNode.CreateString(innerMethod);
            parameters["argumentsJson"] = JNode.CreateString(argumentsJson);
            root["params"] = parameters;
            return root;
        }

        private static Task<IPAddress[]> PublicDns(string host, CancellationToken ct)
        {
            return Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") });
        }

        private static HttpResponseMessage JsonResponse(string body)
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }

        private static string FindRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "MoonLauncher.sln")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new InvalidOperationException("repository root not found");
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(_responder(request));
            }
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, true);
                }
            }
            catch
            {
            }
        }
    }
}
