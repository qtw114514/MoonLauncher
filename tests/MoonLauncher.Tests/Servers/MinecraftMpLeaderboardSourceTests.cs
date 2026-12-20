using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class MinecraftMpLeaderboardSourceTests : IDisposable
    {
        private readonly HttpListener _listener;
        private readonly string _baseUrl;
        private readonly object _gate = new object();
        private readonly List<string> _requestedPaths = new List<string>();
        private Func<string, string> _router;

        public MinecraftMpLeaderboardSourceTests()
        {
            _listener = new HttpListener();
            int port = GetFreePort();
            _baseUrl = "http://127.0.0.1:" + port;
            _listener.Prefixes.Add(_baseUrl + "/");
            _listener.Start();
            _router = path => "<html>empty</html>";
            Task.Run(HandleLoop);
        }

        public void Dispose()
        {
            try { _listener.Stop(); } catch (Exception) { }
            try { _listener.Close(); } catch (Exception) { }
        }

        [Fact]
        public void FetchesPagesUntilWholePageBelowThreshold()
        {
            _router = path =>
            {
                if (path == "/servers/players/")
                {
                    return Page(Row("big1.example.com", 5000) + Row("big2.example.com", 3000));
                }

                if (path == "/servers/players/2/")
                {
                    return Page(Row("small.example.com", 50));
                }

                return null;
            };
            var source = CreateSource(maxPages: 20);

            List<NetworkServerSeed> seeds = source.LoadSeeds();

            Assert.Equal(ServerLeaderboardOrigin.Live, source.LastOrigin);
            Assert.False(source.LastSourceUnavailable);
            Assert.Equal(3, seeds.Count);
            Assert.Equal(
                new List<string> { "/servers/players/", "/servers/players/2/" },
                SnapshotRequests());
        }

        [Fact]
        public void RespectsMaxPages()
        {
            _router = path => Page(Row("huge.example.com", 5000));
            var source = CreateSource(maxPages: 3);

            List<NetworkServerSeed> seeds = source.LoadSeeds();

            Assert.Equal(3, seeds.Count);
            Assert.Equal(3, SnapshotRequests().Count);
        }

        [Fact]
        public void UsesInMemoryCacheWithinTtl()
        {
            _router = path => Page(Row("cached.example.com", 50));
            var source = CreateSource(cacheMilliseconds: 60000);

            List<NetworkServerSeed> first = source.LoadSeeds();
            ServerLeaderboardOrigin firstOrigin = source.LastOrigin;
            List<NetworkServerSeed> second = source.LoadSeeds();

            Assert.Equal(ServerLeaderboardOrigin.Live, firstOrigin);
            Assert.Equal(ServerLeaderboardOrigin.Cached, source.LastOrigin);
            Assert.Single(second);
            Assert.Equal("cached.example.com", second[0].Host);
            Assert.Single(SnapshotRequests());
        }

        [Fact]
        public void FailureAfterCacheServesStaleCacheAndReportsUnavailable()
        {
            _router = path => Page(Row("stale.example.com", 50));
            var source = CreateSource(cacheMilliseconds: 50);
            source.LoadSeeds();
            Thread.Sleep(120);
            _router = path => null;

            List<NetworkServerSeed> seeds = source.LoadSeeds();

            Assert.Equal(ServerLeaderboardOrigin.Cached, source.LastOrigin);
            Assert.True(source.LastSourceUnavailable);
            Assert.Single(seeds);
            Assert.Equal("stale.example.com", seeds[0].Host);
        }

        [Fact]
        public void FailureWithoutCacheFallsBackToEmbeddedManifest()
        {
            var deadListener = new HttpListener();
            int port = GetFreePort();
            string deadBase = "http://127.0.0.1:" + port;
            deadListener.Prefixes.Add(deadBase + "/");
            deadListener.Start();
            deadListener.Stop();
            var source = new MinecraftMpLeaderboardSource(
                new NetHttpClient(), deadBase, 2, 60000, 0, 30000);

            List<NetworkServerSeed> seeds = source.LoadSeeds();

            Assert.Equal(ServerLeaderboardOrigin.Embedded, source.LastOrigin);
            Assert.True(source.LastSourceUnavailable);
            Assert.True(seeds.Count >= 4);
            Assert.True(seeds[0].VerifiedOnlineMode.HasValue);
        }

        [Fact]
        public void UnparseablePageYieldsEmptyLiveResult()
        {
            _router = path => "<html>structure changed</html>";
            var source = CreateSource();

            List<NetworkServerSeed> seeds = source.LoadSeeds();

            Assert.Equal(ServerLeaderboardOrigin.Live, source.LastOrigin);
            Assert.False(source.LastSourceUnavailable);
            Assert.Empty(seeds);
        }

        private MinecraftMpLeaderboardSource CreateSource(int maxPages = 20, int cacheMilliseconds = 60000)
        {
            return new MinecraftMpLeaderboardSource(new NetHttpClient(), _baseUrl, maxPages, cacheMilliseconds, 0, 30000);
        }

        private List<string> SnapshotRequests()
        {
            lock (_gate)
            {
                return new List<string>(_requestedPaths);
            }
        }

        private void HandleLoop()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = _listener.GetContext();
                }
                catch (Exception)
                {
                    return;
                }

                lock (_gate)
                {
                    _requestedPaths.Add(context.Request.Url.AbsolutePath);
                }

                string html = _router(context.Request.Url.AbsolutePath);
                if (html == null)
                {
                    context.Response.StatusCode = 404;
                    context.Response.Close();
                    continue;
                }

                byte[] bytes = Encoding.UTF8.GetBytes(html);
                context.Response.ContentType = "text/html; charset=utf-8";
                context.Response.ContentLength64 = bytes.Length;
                context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                context.Response.Close();
            }
        }

        private static int GetFreePort()
        {
            var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static string Page(string rows)
        {
            return "<html><body><table class=\"servers-table\"><tbody>" + rows + "</tbody></table></body></html>";
        }

        private static string Row(string address, int players)
        {
            return "<tr height=\"120\">"
                + "<td class=\"hidden-xs text-center\"><strong>#1</strong></td>"
                + "<td><div class=\"server-card\"><div class=\"server-ip-group\"><div class=\"server-ip-main\">"
                + "<a href=\"/server-s1\" class=\"btn-server-ip\">" + address + "</a>"
                + "</div><div class=\"server-ip-copy\">"
                + "<button type=\"button\" class=\"btn-server-ip clipboard\" data-clipboard-text=\"" + address + "\">copy</button>"
                + "</div></div></div></td>"
                + "<td class=\"hidden-xs server-about\">"
                + "<div class=\"server-title-responsive text-dark\"><a href=\"/server-s1\">Name " + address + "</a></div>"
                + "<div class=\"server-description\">desc</div>"
                + "</td>"
                + "<td class=\"hidden-xs\">"
                + "<button type=\"button\" class=\"btn btn-success btn-xs\">Online</button>"
                + "<button type=\"button\" class=\"btn btn-default btn-xs\"><i class=\"fa fa-users\" aria-hidden=\"true\"></i> <strong>"
                + players + "</strong><small> / 1000</small></button>"
                + "</td>"
                + "</tr>";
        }
    }
}
