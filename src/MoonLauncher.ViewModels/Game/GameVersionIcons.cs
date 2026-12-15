using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using MoonLauncher.Core.Game;

namespace MoonLauncher.ViewModels.Game
{
    public static class GameVersionIcons
    {
        public const string ReleaseAsset = "grass.png";
        public const string SnapshotAsset = "dirt.png";
        public const string AprilFoolsAsset = "command_block.png";
        public const string AncientAsset = "cobblestone.png";

        private static readonly TimeSpan WikiAprilFoolsOffset = TimeSpan.FromHours(2);
        private static readonly Regex StandardSnapshotPattern = new Regex(@"^\d{2}w\d{2}[a-z]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> KnownAprilFoolsIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "2point0",
            "2.0",
            "15w14a",
            "1.RV-Pre1",
            "3D Shareware v1.34",
            "20w14infinite",
            "20w14∞",
            "22w13oneblockatatime",
            "23w13a_or_b",
            "24w14potato",
            "24w14a",
            "25w14craftmine",
            "26w14a",
        };

        public static string AssetFor(string versionId, string type, DateTime releaseTime)
        {
            bool isSnapshot = string.Equals(type, "snapshot", StringComparison.OrdinalIgnoreCase);
            if (KnownAprilFoolsIds.Contains(versionId) || (isSnapshot && IsAprilFools(versionId, releaseTime)))
            {
                return AprilFoolsAsset;
            }

            if (isSnapshot)
            {
                return SnapshotAsset;
            }

            if (string.Equals(type, "old_alpha", StringComparison.OrdinalIgnoreCase)
                || string.Equals(type, "old_beta", StringComparison.OrdinalIgnoreCase))
            {
                return AncientAsset;
            }

            return ReleaseAsset;
        }

        public static string AssetForEntry(VersionEntry entry)
        {
            return entry == null ? ReleaseAsset : AssetFor(entry.Id, entry.Type, entry.ReleaseTime);
        }

        public static string AssetForInstalled(InstalledVersion version, IEnumerable<VersionEntry> manifest)
        {
            if (version == null)
            {
                return ReleaseAsset;
            }

            if (manifest != null)
            {
                foreach (VersionEntry entry in manifest)
                {
                    if (entry != null && string.Equals(entry.Id, version.McVersion, StringComparison.OrdinalIgnoreCase))
                    {
                        return AssetForEntry(entry);
                    }
                }
            }

            return AssetFor(version.McVersion ?? version.Id, version.Type, DateTime.MinValue);
        }

        public static bool IsAprilFools(string versionId, DateTime releaseTime)
        {
            if (string.IsNullOrEmpty(versionId))
            {
                return false;
            }

            if (KnownAprilFoolsIds.Contains(versionId))
            {
                return true;
            }

            if (releaseTime == DateTime.MinValue || StandardSnapshotPattern.IsMatch(versionId))
            {
                return false;
            }

            DateTime localRelease = releaseTime.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(releaseTime, DateTimeKind.Utc)
                : releaseTime.ToUniversalTime();
            DateTime wikiTime = localRelease.Add(WikiAprilFoolsOffset);
            return wikiTime.Month == 4 && wikiTime.Day == 1;
        }
    }
}
