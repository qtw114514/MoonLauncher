using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.PluginHost;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class HostHttpProxyTests
    {
        [Theory]
        [InlineData("http://api.example.com/")]
        [InlineData("https://api.example.com:8443/")]
        [InlineData("https://user:pw@api.example.com/")]
        [InlineData("https://evil.example.com/")]
        [InlineData("https://sub.api.example.com/")]
        [InlineData("https://api.example.com.evil.com/")]
        public async Task RejectsNonHttpsPortsCredentialsAndUnauthorizedDomains(string url)
        {
            using var proxy = new HostHttpProxy(new[] { "api.example.com" }, new StubHandler(_ => Json("{}")), PublicDns);
            RpcException error = await Assert.ThrowsAsync<RpcException>(() => proxy.SendAsync(Args(url), CancellationToken.None));
            Assert.Equal(-32007, error.Code);
        }

        [Fact]
        public async Task WildcardRuleMatchesOnlySubdomains()
        {
            using var proxy = new HostHttpProxy(new[] { "*.example.com" }, new StubHandler(_ => Json("{}")), PublicDns);
            await proxy.SendAsync(Args("https://a.b.example.com/data"), CancellationToken.None);
            await Assert.ThrowsAsync<RpcException>(() => proxy.SendAsync(Args("https://example.com/data"), CancellationToken.None));
            await Assert.ThrowsAsync<RpcException>(() => proxy.SendAsync(Args("https://badexample.com/data"), CancellationToken.None));
        }

        [Theory]
        [InlineData("127.0.0.1")]
        [InlineData("10.0.0.5")]
        [InlineData("172.16.0.1")]
        [InlineData("192.168.1.10")]
        [InlineData("169.254.169.254")]
        [InlineData("100.64.0.1")]
        [InlineData("100.127.255.254")]
        [InlineData("64:ff9b::0808:0808")]
        [InlineData("2002:c000:0204::1")]
        [InlineData("2001:0:4136:e378:8000:62bf:3dff:fdd1")]
        [InlineData("::1")]
        [InlineData("fe80::1")]
        [InlineData("::ffff:127.0.0.1")]
        public async Task RejectsPrivateLoopbackAndMetadataAddresses(string ip)
        {
            using var proxy = new HostHttpProxy(new[] { "api.example.com" }, new StubHandler(_ => Json("{}")),
                (_, _) => Task.FromResult(new[] { IPAddress.Parse(ip) }));
            RpcException error = await Assert.ThrowsAsync<RpcException>(() => proxy.SendAsync(Args("https://api.example.com/"), CancellationToken.None));
            Assert.Equal(-32008, error.Code);
        }

        [Theory]
        [InlineData("1.1.1.1", true)]
        [InlineData("8.8.8.8", true)]
        [InlineData("93.184.216.34", true)]
        [InlineData("2606:4700:4700::1111", true)]
        [InlineData("9.0.0.1", true)]
        [InlineData("100.63.255.255", true)]
        [InlineData("100.128.0.1", true)]
        [InlineData("64:ff9b:1::1", false)]
        [InlineData("100.64.0.0", false)]
        [InlineData("100.64.0.1", false)]
        [InlineData("100.127.255.255", false)]
        [InlineData("192.0.0.8", false)]
        [InlineData("64:ff9b::7f00:1", false)]
        [InlineData("64:ff9b:1::7f00:1", false)]
        [InlineData("::127.0.0.1", false)]
        [InlineData("::ffff:0:127.0.0.1", false)]
        [InlineData("2001:db8::1", false)]
        [InlineData("fec0::1", false)]
        [InlineData("2002:7f00:1::1", false)]
        [InlineData("2001::1", false)]
        public void ClassifiesPublicUnicastAddresses(string ip, bool expected)
        {
            Assert.Equal(expected, HostHttpProxy.IsPublicUnicast(IPAddress.Parse(ip)));
        }

        [Fact]
        public async Task RedirectsToUnauthorizedTargetsAreBlockedAndRedirectLimitEnforced()
        {
            using var proxy = new HostHttpProxy(new[] { "api.example.com" }, new StubHandler(req =>
                new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example.com/steal") } }), PublicDns);
            RpcException blocked = await Assert.ThrowsAsync<RpcException>(() => proxy.SendAsync(Args("https://api.example.com/a"), CancellationToken.None));
            Assert.Equal(-32007, blocked.Code);

            using var looping = new HostHttpProxy(new[] { "api.example.com" }, new StubHandler(req =>
                new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(req.RequestUri!, "/next") } }), PublicDns);
            RpcException limit = await Assert.ThrowsAsync<RpcException>(() => looping.SendAsync(Args("https://api.example.com/a"), CancellationToken.None));
            Assert.Equal(-32010, limit.Code);
        }

        [Fact]
        public async Task EnforcesMethodRequestAndResponseLimitsAndStripsSensitiveHeaders()
        {
            HttpRequestMessage captured = null;
            using var proxy = new HostHttpProxy(new[] { "api.example.com" }, new StubHandler(req =>
            {
                captured = req;
                return Json("{\"ok\":true}");
            }), PublicDns);
            RpcException badMethod = await Assert.ThrowsAsync<RpcException>(() => proxy.SendAsync(Args("https://api.example.com/", "DELETE"), CancellationToken.None));
            Assert.Equal(-32602, badMethod.Code);
            RpcException bigRequest = await Assert.ThrowsAsync<RpcException>(() => proxy.SendAsync(Args("https://api.example.com/", "POST", new string('x', 65537)), CancellationToken.None));
            Assert.Equal(-32602, bigRequest.Code);

            JsonObject result = await proxy.SendAsync(Args("https://api.example.com/", "POST", "{\"x\":1}"), CancellationToken.None);
            Assert.Equal(200, result["status"]!.GetValue<int>());
            Assert.NotNull(captured);
            Assert.False(captured.Headers.Contains("Authorization"));
            Assert.False(captured.Headers.Contains("Cookie"));
            Assert.False(captured.Headers.Contains("Proxy-Authorization"));

            using var oversized = new HostHttpProxy(new[] { "api.example.com" }, new StubHandler(_ => Json(new string('x', HostHttpProxy.MaximumResponseBytes + 1))), PublicDns);
            RpcException tooBig = await Assert.ThrowsAsync<RpcException>(() => oversized.SendAsync(Args("https://api.example.com/"), CancellationToken.None));
            Assert.Equal(-32013, tooBig.Code);
        }

        private static JsonObject Args(string url, string method = "GET", string body = "")
        {
            var node = new JsonObject { ["url"] = url, ["method"] = method };
            if (body.Length > 0) node["body"] = body;
            return node;
        }

        private static HttpResponseMessage Json(string text)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }

        private static Task<System.Net.IPAddress[]> PublicDns(string _, CancellationToken __)
        {
            return Task.FromResult(new[] { System.Net.IPAddress.Parse("93.184.216.34") });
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
    }
}
