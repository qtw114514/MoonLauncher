using System.Collections.Generic;
using System.Globalization;
using MoonLauncher.Avalonia.Converters;
using MoonLauncher.Core.Content;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public sealed class GameVersionRangeAndBadgeTests
    {
        [Fact]
        public void RangeConverterReturnsMinAndMaxSortedNumerically()
        {
            var converter = new GameVersionRangeConverter();
            object result = converter.Convert(new List<string> { "1.20.1", "1.14", "26.4.1", "1.14.4" }, typeof(string), null, CultureInfo.InvariantCulture);
            Assert.Equal("1.14 ~ 26.4.1", result);
        }

        [Fact]
        public void RangeConverterHandlesSingleAndEmptyInputs()
        {
            var converter = new GameVersionRangeConverter();
            Assert.Equal("1.20.1", converter.Convert(new List<string> { "1.20.1", "1.20.1" }, typeof(string), null, CultureInfo.InvariantCulture));
            Assert.Equal(string.Empty, converter.Convert(new List<string>(), typeof(string), null, CultureInfo.InvariantCulture));
            Assert.Equal(string.Empty, converter.Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
        }

        [Fact]
        public void DetailGroupsMarkNonTargetVersionsAndTheirRowsAsIncompatible()
        {
            var both = new ProjectFileEntry { FileName = "both.jar", DisplayName = "both" };
            both.GameVersions.AddRange(new[] { "1.20.1", "1.14" });
            var latest = new ProjectFileEntry { FileName = "new.jar", DisplayName = "new" };
            latest.GameVersions.Add("1.21.1");
            var files = new List<ProjectFileEntry> { both, latest };

            IList<DetailFileGroup> groups = DetailFileGroup.Build(files, "1.20.1");
            foreach (DetailFileGroup group in groups)
            {
                bool shouldMatch = group.GroupKey == "1.20.1";
                Assert.Equal(shouldMatch, group.IsCompatible);
                Assert.Equal(!shouldMatch, group.ShowIncompatibleBadge);
                foreach (DetailFileRow row in group.Items)
                {
                    Assert.Equal(!shouldMatch, row.ShowIncompatibleBadge);
                }
            }
        }

        [Fact]
        public void DetailGroupsWithoutTargetDoNotShowIncompatibleBadges()
        {
            var item = new ProjectFileEntry { FileName = "a.jar", DisplayName = "a" };
            item.GameVersions.Add("1.14");
            var files = new List<ProjectFileEntry> { item };
            foreach (DetailFileGroup group in DetailFileGroup.Build(files, null))
            {
                Assert.False(group.ShowIncompatibleBadge);
                Assert.False(group.Items[0].ShowIncompatibleBadge);
            }
        }
    }
}
