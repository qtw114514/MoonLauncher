using System;
using System.Collections.Generic;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class DetailFileGroupTests
    {
        [Fact]
        public void BuildUsesNumericVersionOrderAndExpandsNewestWithoutTarget()
        {
            var groups = DetailFileGroup.Build(new List<ProjectFileEntry>
            {
                File("old", "1.9"),
                File("patch-4", "1.20.4"),
                File("unknown", null),
                File("patch-10", "1.20.10"),
            }, null);

            Assert.Equal(new[] { "1.20.10", "1.20.4", "1.9", string.Empty }, Keys(groups));
            Assert.True(groups[0].IsExpanded);
            Assert.False(groups[1].IsExpanded);
            Assert.False(groups[2].IsExpanded);
            Assert.False(groups[3].IsExpanded);
            Assert.Equal(L.ContentUi.UnknownVersion + " · " + string.Format(L.ContentUi.GroupCountFormat, 1), groups[3].Title);
        }

        [Fact]
        public void BuildPinsTargetVersionAndCollapsesOtherGroups()
        {
            var groups = DetailFileGroup.Build(new List<ProjectFileEntry>
            {
                File("newest", "1.21.1"),
                File("target", "1.20.1"),
                File("later-patch", "1.20.10"),
            }, "1.20.1");

            Assert.Equal(new[] { "1.20.1", "1.21.1", "1.20.10" }, Keys(groups));
            Assert.True(groups[0].IsExpanded);
            Assert.False(groups[1].IsExpanded);
            Assert.False(groups[2].IsExpanded);
        }

        [Fact]
        public void BuildSortsRowsNewestFirstAndPlacesMissingDatesLast()
        {
            var groups = DetailFileGroup.Build(new List<ProjectFileEntry>
            {
                File("undated", "1.20.1"),
                File("old", "1.20.1", new DateTimeOffset(2023, 2, 3, 4, 5, 6, TimeSpan.Zero)),
                File("new", "1.20.1", new DateTimeOffset(2024, 3, 4, 5, 6, 7, TimeSpan.Zero)),
                File("other", "1.19.4"),
            }, null);

            Assert.Equal(new[] { "new", "old", "undated" }, Ids(groups[0].Items));
            Assert.Equal("2024-03-04", groups[0].Items[0].PublishDateText);
            Assert.Equal(string.Empty, groups[0].Items[2].PublishDateText);
        }

        [Fact]
        public void RowsExposeLocalizedBadgesForEveryReleaseType()
        {
            var release = new DetailFileRow(File("release", "1.20.1"));
            var betaEntry = File("beta", "1.20.1");
            betaEntry.ReleaseType = "beta";
            var alphaEntry = File("alpha", "1.20.1");
            alphaEntry.ReleaseType = "alpha";

            Assert.Equal(DetailFileBadgeKind.Release, release.TypeBadgeKind);
            Assert.Equal(L.ContentUi.TypeRelease, release.TypeLabel);
            Assert.True(release.IsRelease);
            Assert.Equal(DetailFileBadgeKind.Beta, new DetailFileRow(betaEntry).TypeBadgeKind);
            Assert.Equal(L.ContentUi.TypeBeta, new DetailFileRow(betaEntry).TypeLabel);
            Assert.Equal(DetailFileBadgeKind.Alpha, new DetailFileRow(alphaEntry).TypeBadgeKind);
            Assert.Equal(L.ContentUi.TypeAlpha, new DetailFileRow(alphaEntry).TypeLabel);
        }

        [Fact]
        public void ToggleCommandChangesOnlyItsOwnGroup()
        {
            var groups = DetailFileGroup.Build(new List<ProjectFileEntry>
            {
                File("new", "1.21"),
                File("old", "1.20"),
            }, null);

            groups[1].ToggleCommand.Execute(null);

            Assert.True(groups[0].IsExpanded);
            Assert.True(groups[1].IsExpanded);
            groups[0].ToggleCommand.Execute(null);
            Assert.False(groups[0].IsExpanded);
        }

        [Fact]
        public void MultiVersionFileAppearsInEveryDeclaredVersionGroup()
        {
            var multi = File("multi", "1.20");
            multi.GameVersions.Add("1.20.1");
            multi.GameVersions.Add("1.20.1");

            var groups = DetailFileGroup.Build(new List<ProjectFileEntry> { multi }, "1.20.1");

            Assert.Equal(new[] { "1.20.1", "1.20" }, Keys(groups));
            Assert.Single(groups[0].Items);
            Assert.Single(groups[1].Items);
            Assert.Equal("multi", groups[0].Items[0].Entry.FileId);
            Assert.Equal("multi", groups[1].Items[0].Entry.FileId);
        }

        private static ProjectFileEntry File(string id, string version, DateTimeOffset? publishTime = null)
        {
            var file = new ProjectFileEntry
            {
                FileId = id,
                DisplayName = id,
                FileName = id + ".jar",
                PublishTime = publishTime,
            };
            if (version != null)
            {
                file.GameVersions.Add(version);
            }

            return file;
        }

        private static string[] Keys(IList<DetailFileGroup> groups)
        {
            var keys = new string[groups.Count];
            for (int i = 0; i < groups.Count; i++)
            {
                keys[i] = groups[i].GroupKey;
            }

            return keys;
        }

        private static string[] Ids(IList<DetailFileRow> rows)
        {
            var ids = new string[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                ids[i] = rows[i].Entry.FileId;
            }

            return ids;
        }
    }
}
