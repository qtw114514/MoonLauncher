using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetGridLayoutTests
    {
        [Theory]
        [InlineData(400, 2)]
        [InlineData(559, 2)]
        [InlineData(560, 3)]
        [InlineData(739, 3)]
        [InlineData(740, 4)]
        [InlineData(1200, 4)]
        public void ResolvesExpectedColumnCount(double width, int expectedColumns)
        {
            Assert.Equal(expectedColumns, WidgetGridLayout.ResolveColumns(width));
        }

        [Fact]
        public void EmptyItemsReturnZeroHeight()
        {
            WidgetGridResult result = WidgetGridLayout.Compute(800, new WidgetGridSpan[0]);
            Assert.Equal(4, result.Columns);
            Assert.Equal(0, result.TotalHeight);
            Assert.Empty(result.Placements);
        }

        [Fact]
        public void PacksSmallMediumAndLargeWithExactTwoRowAlignment()
        {
            var items = new[]
            {
                new WidgetGridSpan(2, 2),
                new WidgetGridSpan(1, 1),
                new WidgetGridSpan(1, 1),
                new WidgetGridSpan(2, 1),
            };

            WidgetGridResult result = WidgetGridLayout.Compute(992, items);

            Assert.Equal(4, result.Columns);
            Assert.Equal(WidgetGridLayout.MaxCellWidth, result.CellSize);
            Assert.True(result.OffsetX > 0);
            Assert.Equal(4, result.Placements.Count);

            WidgetGridPlacement large = result.Placements[0];
            WidgetGridPlacement small1 = result.Placements[1];
            WidgetGridPlacement small2 = result.Placements[2];
            WidgetGridPlacement medium = result.Placements[3];

            Assert.Equal(0, large.Row);
            Assert.Equal(0, large.Column);
            Assert.Equal(0, small1.Row);
            Assert.Equal(2, small1.Column);
            Assert.Equal(0, small2.Row);
            Assert.Equal(3, small2.Column);
            Assert.Equal(1, medium.Row);
            Assert.Equal(2, medium.Column);

            Assert.Equal(medium.Y + medium.BodyHeight, large.Y + large.BodyHeight);
            Assert.Equal(medium.Y + medium.Height, large.Y + large.Height);
            Assert.Equal(large.Y + large.Height, result.TotalHeight);
            Assert.Equal(2 * result.CellSize + WidgetGridLayout.Gutter, large.Width);
        }

        [Fact]
        public void NarrowWidthShrinksWithoutHorizontalOverflow()
        {
            var items = new[]
            {
                new WidgetGridSpan(2, 1),
                new WidgetGridSpan(1, 1),
                new WidgetGridSpan(1, 1),
            };

            WidgetGridResult result = WidgetGridLayout.Compute(300, items);

            Assert.Equal(2, result.Columns);
            Assert.True(result.TotalWidth <= 300.01);
            Assert.Equal(0, result.OffsetX);
            foreach (WidgetGridPlacement placement in result.Placements)
            {
                Assert.True(placement.X + placement.Width <= 300.01);
            }
        }

        [Fact]
        public void MapsSizeStringsToSpans()
        {
            Assert.Equal(1, WidgetGridLayout.ColumnSpanForSize("sm"));
            Assert.Equal(1, WidgetGridLayout.RowSpanForSize("sm"));
            Assert.Equal(2, WidgetGridLayout.ColumnSpanForSize("md"));
            Assert.Equal(1, WidgetGridLayout.RowSpanForSize("md"));
            Assert.Equal(2, WidgetGridLayout.ColumnSpanForSize("lg"));
            Assert.Equal(2, WidgetGridLayout.RowSpanForSize("lg"));
            Assert.Equal(2, WidgetGridLayout.ColumnSpanForSize(null));
            Assert.Equal(1, WidgetGridLayout.RowSpanForSize(null));
        }

        [Fact]
        public void FindDropIndexMatchesDirectCardAndNearestFallback()
        {
            Assert.Equal(-1, WidgetGridLayout.FindDropIndex(null, 10, 10));
            WidgetGridResult empty = WidgetGridLayout.Compute(800, new WidgetGridSpan[0]);
            Assert.Equal(-1, WidgetGridLayout.FindDropIndex(empty, 10, 10));

            var items = new[]
            {
                new WidgetGridSpan(2, 2),
                new WidgetGridSpan(1, 1),
                new WidgetGridSpan(1, 1),
                new WidgetGridSpan(2, 1),
            };
            WidgetGridResult result = WidgetGridLayout.Compute(992, items);

            for (int i = 0; i < result.Placements.Count; i++)
            {
                WidgetGridPlacement p = result.Placements[i];
                Assert.Equal(i, WidgetGridLayout.FindDropIndex(result, p.X + p.Width / 2.0, p.Y + p.Height / 2.0));
            }

            WidgetGridPlacement last = result.Placements[3];
            Assert.Equal(3, WidgetGridLayout.FindDropIndex(result, last.X + last.Width + 200, last.Y + last.Height + 200));
        }

        [Fact]
        public void ComputePreviewMapsPermutedPositionsBackToOriginalIndices()
        {
            var items = new[]
            {
                new WidgetGridSpan(2, 1),
                new WidgetGridSpan(1, 1),
                new WidgetGridSpan(1, 1),
            };

            WidgetGridResult baseline = WidgetGridLayout.Compute(992, items);
            WidgetGridResult preview = WidgetGridLayout.ComputePreview(992, items, 0, 2);

            Assert.Equal(3, preview.Placements.Count);
            Assert.Equal(0, preview.Placements[1].Column);
            Assert.Equal(1, preview.Placements[2].Column);
            Assert.Equal(2, preview.Placements[0].Column);
            Assert.True(preview.Placements[1].X < baseline.Placements[1].X);
            Assert.True(preview.Placements[2].X < baseline.Placements[2].X);
            Assert.True(preview.Placements[0].X > baseline.Placements[0].X);

            WidgetGridResult identity = WidgetGridLayout.ComputePreview(992, items, 1, 1);
            Assert.Equal(baseline.Placements[0].X, identity.Placements[0].X);
            Assert.Equal(baseline.Placements[1].X, identity.Placements[1].X);
            Assert.Equal(baseline.Placements[2].X, identity.Placements[2].X);
        }

        [Fact]
        public void SpringMotionConvergesSmoothlyAndInstantModeSnaps()
        {
            var motion = new WidgetCardMotionState();
            motion.OffsetX.Value = 200.0;
            motion.OffsetX.Target = 0.0;
            motion.Scale.Value = 1.035;
            motion.Scale.Target = 1.0;

            bool active = motion.Step(1.0 / 60.0, false);
            Assert.True(active);
            Assert.True(motion.OffsetX.Value < 200.0);
            Assert.True(motion.OffsetX.Velocity < 0.0);

            int frames = 0;
            while (active && frames < 180)
            {
                active = motion.Step(1.0 / 60.0, false);
                frames++;
            }

            Assert.False(active);
            Assert.Equal(0.0, motion.OffsetX.Value);
            Assert.Equal(1.0, motion.Scale.Value);

            var reduced = new WidgetCardMotionState();
            reduced.OffsetX.Value = 180.0;
            reduced.OffsetX.Target = -40.0;
            reduced.Scale.Value = 1.035;
            reduced.Scale.Target = 1.0;

            Assert.False(reduced.Step(1.0 / 60.0, true));
            Assert.Equal(-40.0, reduced.OffsetX.Value);
            Assert.Equal(1.0, reduced.Scale.Value);
        }

        [Fact]
        public void SizeMorphAnimatesOnSpanChangeAndSnapsOnPlainResizeOrReducedMotion()
        {
            var motion = new WidgetCardMotionState
            {
                HasArranged = true,
                LastColumnSpan = 1,
                LastRowSpan = 1,
            };
            motion.Width.Snap(180.0);
            motion.Height.Snap(206.0);

            motion.SyncSizeTarget(196.0, 222.0, 1, 1, false);
            Assert.False(motion.IsSizeActive);
            Assert.Equal(196.0, motion.Width.Value);
            Assert.Equal(222.0, motion.Height.Value);

            motion.SyncSizeTarget(408.0, 460.0, 2, 2, false);
            Assert.True(motion.IsSizeActive);
            Assert.Equal(196.0, motion.Width.Value);
            Assert.Equal(408.0, motion.Width.Target);
            Assert.Equal(222.0, motion.Height.Value);
            Assert.Equal(460.0, motion.Height.Target);

            bool changed;
            bool active = motion.StepSize(1.0 / 60.0, false, out changed);
            Assert.True(active);
            Assert.True(changed);
            Assert.True(motion.Width.Value > 196.0);
            Assert.True(motion.Height.Value > 222.0);

            int frames = 0;
            while (active && frames < 180)
            {
                active = motion.StepSize(1.0 / 60.0, false, out changed);
                frames++;
            }

            Assert.False(active);
            Assert.Equal(408.0, motion.Width.Value);
            Assert.Equal(460.0, motion.Height.Value);

            motion.SyncSizeTarget(196.0, 222.0, 1, 1, true);
            Assert.False(motion.IsSizeActive);
            Assert.Equal(196.0, motion.Width.Value);
            Assert.Equal(222.0, motion.Height.Value);
        }
    }
}
