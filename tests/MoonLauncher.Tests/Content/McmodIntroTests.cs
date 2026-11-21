using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class McmodIntroTests
    {
        [Fact]
        public void ExtractsClassIdFromSearchPage()
        {
            const string html = "<html><body><a href=\"https://www.mcmod.cn/class/1234.html\">钠</a></body></html>";
            Assert.Equal("1234", McmodIntro.ExtractClassId(html));
        }

        [Fact]
        public void SearchMatchSkipsUnrelatedFirstResult()
        {
            const string html = "<a href=\"https://www.mcmod.cn/class/1.html\">钠的附属</a>"
                + "<a href=\"https://www.mcmod.cn/class/2.html\">Sodium</a>";

            Assert.Equal("2", McmodIntro.ExtractClassId(html, "Sodium"));
            Assert.Null(McmodIntro.ExtractClassId(html, "完全不同的模组"));
        }

        [Fact]
        public void ExtractClassIdReturnsNullWhenNoLink()
        {
            Assert.Null(McmodIntro.ExtractClassId("<html>no results</html>"));
            Assert.Null(McmodIntro.ExtractClassId(null));
        }

        [Fact]
        public void ExtractsIntroFromMetaDescription()
        {
            const string html = "<html><head><meta name=\"description\" "
                + "content=\"钠是一个渲染优化模组，我的世界MOD百科，提供Minecraft(我的世界)MOD(模组)物品资料介绍教程攻略和MOD下载。\"></head></html>";
            Assert.Equal("钠是一个渲染优化模组", McmodIntro.ExtractIntro(html));
        }

        [Fact]
        public void ExtractsIntroFromIntroBlockWhenNoMeta()
        {
            const string html = "<html><body><div class=\"intro\"><p>hello <b>world</b> &amp; friends</p></div></body></html>";
            Assert.Equal("hello world & friends", McmodIntro.ExtractIntro(html));
        }

        [Fact]
        public void ExtractIntroReturnsNullForEmptyPage()
        {
            Assert.Null(McmodIntro.ExtractIntro("<html></html>"));
        }

        [Fact]
        public async Task FetchRunsSearchThenClassPage()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://search.mcmod.cn/s?key=" + Uri.EscapeDataString("钠")] =
                "<a href=\"https://www.mcmod.cn/class/1234.html\">钠</a>";
            fake.Texts["https://www.mcmod.cn/class/1234.html"] =
                "<meta name=\"description\" content=\"钠是一个渲染优化模组，我的世界MOD百科，后缀。\">";
            var intro = new McmodIntro(fake);

            McmodIntroText result = await intro.FetchAsync("钠", CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal("钠是一个渲染优化模组", result.Text);
            Assert.Equal("https://www.mcmod.cn/class/1234.html", result.Url);
        }

        [Fact]
        public async Task FailureDegradesToNull()
        {
            var intro = new McmodIntro(new FakeHttpClient());

            McmodIntroText result = await intro.FetchAsync("不存在的东西", CancellationToken.None);

            Assert.Null(result);
        }
    }
}
