using System.Collections.Generic;
using System.Text;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class MinecraftMpLeaderboardParserTests
    {
        [Fact]
        public void ParsePageExtractsRows()
        {
            var html = new StringBuilder();
            html.Append("<html><body><table><tbody>");
            html.Append(Row("mc.hypixel.net", "Hypixel Network", 22793, 200000, "Minigames, Skywars", "Home of over 35 unique games"));
            html.Append(Row("mp.mchub.com:25570", "MCHub", 1024, 5000, "Prison", "Prison and Skyblock"));
            html.Append("</tbody></table></body></html>");

            List<NetworkServerSeed> seeds = MinecraftMpLeaderboardParser.ParsePage(html.ToString());

            Assert.Equal(2, seeds.Count);
            Assert.Equal("Hypixel Network", seeds[0].Name);
            Assert.Equal("mc.hypixel.net", seeds[0].Host);
            Assert.Equal(25565, seeds[0].Port);
            Assert.Equal(22793, seeds[0].SitePlayers);
            Assert.Equal("Minigames, Skywars", seeds[0].Category);
            Assert.Equal("Home of over 35 unique games", seeds[0].Description);
            Assert.Equal(NetworkServerSource.Network, seeds[0].Source);
            Assert.False(seeds[0].VerifiedOnlineMode.HasValue);

            Assert.Equal("MCHub", seeds[1].Name);
            Assert.Equal("mp.mchub.com", seeds[1].Host);
            Assert.Equal(25570, seeds[1].Port);
        }

        [Fact]
        public void ParsePageSkipsOfflineRowsAndBrokenRows()
        {
            var html = new StringBuilder();
            html.Append("<table><tbody>");
            html.Append(Row("gone.example.com", "Gone", 0, 100, string.Empty, string.Empty).Replace("btn-success", "btn-danger"));
            html.Append("<tr height=\"120\"><td>no address no players</td></tr>");
            html.Append(Row("ok.example.com", "Ok", 5, 100, string.Empty, string.Empty));
            html.Append("</tbody></table>");

            List<NetworkServerSeed> seeds = MinecraftMpLeaderboardParser.ParsePage(html.ToString());

            Assert.Single(seeds);
            Assert.Equal("ok.example.com", seeds[0].Host);
        }

        [Fact]
        public void ParsePageDecodesEntities()
        {
            var html = new StringBuilder();
            html.Append("<table><tbody>");
            html.Append(Row("mc.example.com", "A &amp; B &#039;C&#039;", 500, 1000, "Skyblock &amp; PvP", "First &lt;Second&gt; &hellip;"));
            html.Append("</tbody></table>");

            List<NetworkServerSeed> seeds = MinecraftMpLeaderboardParser.ParsePage(html.ToString());

            Assert.Single(seeds);
            Assert.Equal("A & B 'C'", seeds[0].Name);
            Assert.Equal("Skyblock & PvP", seeds[0].Category);
            Assert.Equal("First <Second> …", seeds[0].Description);
        }

        [Fact]
        public void ParsePageHandlesEmptyHtml()
        {
            Assert.Empty(MinecraftMpLeaderboardParser.ParsePage(null));
            Assert.Empty(MinecraftMpLeaderboardParser.ParsePage(string.Empty));
            Assert.Empty(MinecraftMpLeaderboardParser.ParsePage("<html>no rows</html>"));
        }

        [Fact]
        public void EmbeddedManifestStillParsesAsFallback()
        {
            List<NetworkServerSeed> seeds;
            Assert.True(NetworkServerManifest.TryParse(NetworkServerManifest.EmbeddedManifestJson, out seeds));
            Assert.True(seeds.Count >= 4);
            Assert.True(seeds[0].VerifiedOnlineMode.HasValue);
        }

        private static string Row(string address, string name, int players, int max, string tags, string description)
        {
            var builder = new StringBuilder();
            builder.Append("<tr height=\"120\">");
            builder.Append("<td class=\"hidden-xs text-center\"><strong>#1</strong></td>");
            builder.Append("<td><div class=\"server-card\">");
            builder.Append("<div class=\"server-ip-group\"><div class=\"server-ip-main\">");
            builder.Append("<a href=\"/server-s1\" class=\"btn-server-ip\">").Append(address).Append("</a>");
            builder.Append("</div><div class=\"server-ip-copy\">");
            builder.Append("<button type=\"button\" class=\"btn-server-ip clipboard\" data-clipboard-action=\"copy\" data-clipboard-text=\"")
                .Append(address).Append("\"><i class=\"fa fa-clone\"></i></button>");
            builder.Append("</div></div></div>");
            builder.Append("<div class=\"visible-xs server-about-m\">");
            builder.Append("<h3><a href=\"/server-s1\" class=\"text-dark\">").Append(name).Append("</a></h3>");
            builder.Append("<button type=\"button\" class=\"btn btn-default btn-xs btn-xs-playercount\"><i class=\"fa fa-users\" aria-hidden=\"true\"></i> <strong>")
                .Append(players).Append("</strong><small> / ").Append(max).Append("</small></button>");
            builder.Append("</div>");
            builder.Append("</td>");
            builder.Append("<td class=\"hidden-xs server-about\">");
            builder.Append("<div class=\"server-title-responsive text-dark\"><a href=\"/server-s1\">").Append(name).Append("</a></div>");
            builder.Append("<div class=\"server-description\">").Append(description).Append("</div>");
            if (!string.IsNullOrEmpty(tags))
            {
                builder.Append("<div class=\"list-server-tags\">");
                foreach (string tag in tags.Split(','))
                {
                    builder.Append("<span class=\"btn btn-tag btn-xs\">").Append(tag.Trim()).Append("</span>");
                }

                builder.Append("</div>");
            }

            builder.Append("</td>");
            builder.Append("<td class=\"hidden-xs\">");
            builder.Append("<button type=\"button\" class=\"btn btn-success btn-xs btn-block-xs\">Online</button>");
            builder.Append("<button type=\"button\" class=\"btn btn-default btn-xs btn-block-xs\"><i class=\"fa fa-users\" aria-hidden=\"true\"></i> <strong>")
                .Append(players).Append("</strong><small> / ").Append(max).Append("</small></button>");
            builder.Append("</td>");
            builder.Append("</tr>");
            return builder.ToString();
        }
    }
}
