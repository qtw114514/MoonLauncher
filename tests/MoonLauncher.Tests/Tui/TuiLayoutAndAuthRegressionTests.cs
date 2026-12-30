using System;
using System.Collections.Generic;
using MoonLauncher.Tui;
using MoonLauncher.Tui.Themes;
using Xunit;

namespace MoonLauncher.Tests.Tui
{
    public sealed class TuiLayoutAndAuthRegressionTests
    {
        [Theory]
        [InlineData(80)]
        [InlineData(90)]
        [InlineData(100)]
        public void NarrowTopBarKeepsTabsAndRightButtonsDisjointAndCollapsesSearchButton(int width)
        {
            int brandWidth = TopBarLayout.MeasureText(TuiComponents.BrandGlyph + " MoonLauncher 0.2.0");
            string[] labels = { "首页", "下载", "联机", "设置", "更多", "插件市场" };
            var tabWidths = new List<int>();
            for (int i = 0; i < labels.Length; i++)
            {
                tabWidths.Add(TopBarLayout.MeasureText(TuiComponents.FormatTabLabel(labels[i], i == 0)));
            }

            TopBarLayout layout = TopBarLayout.Compute(
                width,
                brandWidth,
                tabWidths,
                TopBarLayout.MeasureText(" 搜索 Ctrl+K "),
                TopBarLayout.MeasureText(" 任务 (12) "),
                TopBarLayout.MeasureText(" ☽ "));

            Assert.False(layout.SearchVisible);
            AssertTopBarDisjoint(width, brandWidth, layout, tabWidths.Count);
        }

        [Theory]
        [InlineData(120)]
        [InlineData(140)]
        [InlineData(200)]
        public void WideTopBarPlacesSearchBetweenTabsAndTasksWithoutOverlap(int width)
        {
            int brandWidth = TopBarLayout.MeasureText("☽ MoonLauncher 0.2.0");
            var tabWidths = new List<int> { 12, 12, 12, 12, 12, 14 };
            int searchWidth = TopBarLayout.MeasureText(" Search Ctrl+K ");
            TopBarLayout layout = TopBarLayout.Compute(width, brandWidth, tabWidths, searchWidth, 28, 6);

            Assert.True(layout.SearchVisible);
            Assert.True(layout.SearchX >= 0);
            Assert.True(layout.TasksX >= layout.SearchX + layout.SearchWidth);
            Assert.True(layout.ThemeX >= layout.TasksX + layout.TasksWidth);
            AssertTopBarDisjoint(width, brandWidth, layout, tabWidths.Count);
        }

        [Fact]
        public void ExhaustedTabSpaceTruncatesLastVisibleTabAndHidesRemainingTabs()
        {
            TopBarLayout layout = TopBarLayout.Compute(80, 30, new List<int> { 14, 14, 14, 14 }, 20, 16, 5);

            bool seenTruncated = false;
            for (int i = 0; i < layout.Tabs.Count; i++)
            {
                TopBarTabSlot slot = layout.Tabs[i];
                if (!slot.Visible)
                {
                    continue;
                }

                Assert.False(seenTruncated, "Tabs after a truncated tab must be hidden.");
                Assert.InRange(slot.Width, TopBarLayout.MinTruncatedTabWidth, 14);
                if (slot.Width < 14)
                {
                    seenTruncated = true;
                }
            }

            Assert.True(seenTruncated);
        }

        [Fact]
        public void MeasureTextCountsCjkGlyphsAsTwoColumns()
        {
            Assert.Equal(4, TopBarLayout.MeasureText("首页"));
            Assert.Equal(5, TopBarLayout.MeasureText("A首页"));
            Assert.Equal(0, TopBarLayout.MeasureText(string.Empty));
        }

        private static void AssertTopBarDisjoint(int width, int brandWidth, TopBarLayout layout, int expectedTabCount)
        {
            Assert.Equal(expectedTabCount, layout.Tabs.Count);
            var rects = new List<Tuple<int, int>>();
            rects.Add(Tuple.Create(0, brandWidth));
            for (int i = 0; i < layout.Tabs.Count; i++)
            {
                TopBarTabSlot slot = layout.Tabs[i];
                if (slot.Visible)
                {
                    Assert.True(slot.Width > 0);
                    rects.Add(Tuple.Create(slot.X, slot.Width));
                }
            }

            Assert.True(layout.TasksWidth > 0);
            Assert.True(layout.ThemeWidth > 0);
            rects.Add(Tuple.Create(layout.TasksX, layout.TasksWidth));
            rects.Add(Tuple.Create(layout.ThemeX, layout.ThemeWidth));
            if (layout.SearchVisible)
            {
                rects.Add(Tuple.Create(layout.SearchX, layout.SearchWidth));
            }

            for (int i = 0; i < rects.Count; i++)
            {
                int start = rects[i].Item1;
                int end = start + rects[i].Item2;
                Assert.True(start >= 0 && end <= width, "Control out of bounds: [" + start + ", " + end + ") at width " + width);
                for (int j = i + 1; j < rects.Count; j++)
                {
                    int otherStart = rects[j].Item1;
                    int otherEnd = otherStart + rects[j].Item2;
                    Assert.True(end <= otherStart || otherEnd <= start, "Overlap between [" + start + ", " + end + ") and [" + otherStart + ", " + otherEnd + ") at width " + width);
                }
            }
        }
    }
}
