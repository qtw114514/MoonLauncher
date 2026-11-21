using System.Collections.Generic;
using MoonLauncher.Core.Content;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ZhSearchTests
    {
        private static readonly Dictionary<string, string> Terms = new Dictionary<string, string>(System.StringComparer.Ordinal)
        {
            { "钠", "sodium" },
            { "机械动力", "create" },
            { "物品管理器", "just enough items" },
        };

        [Fact]
        public void DetectsCjkCharacters()
        {
            Assert.True(ZhSearch.ContainsCjk("钠"));
            Assert.True(ZhSearch.ContainsCjk("机械动力mod"));
            Assert.False(ZhSearch.ContainsCjk("sodium"));
            Assert.False(ZhSearch.ContainsCjk(null));
            Assert.False(ZhSearch.ContainsCjk(string.Empty));
        }

        [Fact]
        public void WholeQueryHitReplacesEntirely()
        {
            Assert.Equal("create", ZhSearch.Translate("机械动力", Terms));
        }

        [Fact]
        public void LongestKeyWinsAndUnmatchedCjkIsDropped()
        {
            Assert.Equal("create", ZhSearch.Translate("机械动力教程", Terms));
            Assert.Equal("sodium", ZhSearch.Translate("钠模组", Terms));
        }

        [Fact]
        public void MixedQueryKeepsNonCjkParts()
        {
            Assert.Equal("sodium mod", ZhSearch.Translate("钠 mod", Terms));
            Assert.Equal("just enough items", ZhSearch.Translate("物品管理器怎么用", Terms));
        }

        [Fact]
        public void UnmatchedCjkFallsBackToOriginal()
        {
            Assert.Equal("未知模组 xyz", ZhSearch.Translate("未知模组 xyz", Terms));
        }

        [Fact]
        public void PlainQueryPassesThrough()
        {
            Assert.Equal("sodium", ZhSearch.Translate(" sodium ", Terms));
        }

        [Fact]
        public void EmbeddedTableHasEnoughRealEntries()
        {
            var terms = ZhSearch.LoadTerms();
            Assert.True(terms.Count >= 20);
            Assert.Equal("sodium", terms["钠"]);
            Assert.Equal("create", terms["机械动力"]);
        }
    }
}
