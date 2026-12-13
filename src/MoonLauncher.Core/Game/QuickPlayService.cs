using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Servers;
using MoonLauncher.Core.Settings;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Game
{
    // Quick Play：仅正式版 >= 1.20.1 且目标合法时生成 --quickPlaySingleplayer / --quickPlayMultiplayer
    public static class QuickPlayService
    {
        public const string ModeNone = "";
        public const string ModeSingleplayer = "singleplayer";
        public const string ModeMultiplayer = "multiplayer";

        private static readonly Version MinimumVersion = new Version(1, 20, 1);
        private static readonly Regex PureVersionPattern = new Regex(@"^(\d+)\.(\d+)(?:\.(\d+))?$", RegexOptions.Compiled);
        private static readonly Regex EmbeddedVersionPattern = new Regex(@"(?:^|[^0-9])(\d+\.\d+(?:\.\d+)?)(?:$|[^0-9])", RegexOptions.Compiled);
        private static readonly Regex NonReleasePattern = new Regex(@"(?i)pre|rc|snapshot|beta|alpha|experiment|\d+w\d+a", RegexOptions.Compiled);

        public static bool IsSupportedRelease(VersionInfo info)
        {
            if (info == null) return false;
            if (!string.Equals(info.Type, "release", StringComparison.OrdinalIgnoreCase)) return false;

            Version parsed;
            if (TryParseReleaseVersion(JsonFields.String(info.Json, "moonlauncher:mcVersion"), out parsed)
                && parsed >= MinimumVersion)
            {
                return true;
            }

            if (info.Chain != null && info.Chain.Count > 0
                && TryParseReleaseVersion(info.Chain[info.Chain.Count - 1], out parsed)
                && parsed >= MinimumVersion)
            {
                return true;
            }

            string id = info.Id ?? string.Empty;
            if (TryParseReleaseVersion(id, out parsed))
            {
                return parsed >= MinimumVersion;
            }

            // 自定义版本号（如 1.20.1-Fabric）仅在无快照/预发布标记时提取其中的正式版号
            if (NonReleasePattern.IsMatch(id)) return false;
            Match embedded = EmbeddedVersionPattern.Match(id);
            return embedded.Success
                && TryParseReleaseVersion(embedded.Groups[1].Value, out parsed)
                && parsed >= MinimumVersion;
        }

        public static IList<string> ResolveArguments(
            GameRepo repo,
            CoreSettings settings,
            string versionId,
            VersionInfo info,
            InstanceSettings instance)
        {
            var empty = new List<string>();
            if (repo == null || instance == null || string.IsNullOrEmpty(versionId) || !IsSupportedRelease(info))
            {
                return empty;
            }

            string target = (instance.QuickPlayTarget ?? string.Empty).Trim();
            if (string.Equals(instance.QuickPlayMode, ModeSingleplayer, StringComparison.Ordinal))
            {
                if (!IsSafeWorldName(target)) return empty;
                VersionLoader loader = GameRepo.DetectLoader(info.Json, repo.VersionsDir);
                string savesDir = ContentDirResolver.GetSavesDir(repo, settings, versionId, loader);
                string worldPath = Path.Combine(savesDir, target);
                try
                {
                    if (!Directory.Exists(worldPath)) return empty;
                    if ((File.GetAttributes(worldPath) & FileAttributes.ReparsePoint) != 0) return empty;
                }
                catch (Exception)
                {
                    return empty;
                }

                return new List<string> { "--quickPlaySingleplayer", target };
            }

            if (string.Equals(instance.QuickPlayMode, ModeMultiplayer, StringComparison.Ordinal))
            {
                string error;
                if (!ServerAddressValidator.TryValidate(target, out error)) return empty;
                return new List<string> { "--quickPlayMultiplayer", target };
            }

            return empty;
        }

        private static bool TryParseReleaseVersion(string text, out Version version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            Match match = PureVersionPattern.Match(text.Trim());
            if (!match.Success) return false;

            int major = int.Parse(match.Groups[1].Value);
            int minor = int.Parse(match.Groups[2].Value);
            int patch = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0;
            version = new Version(major, minor, patch);
            return true;
        }

        private static bool IsSafeWorldName(string name)
        {
            return !string.IsNullOrEmpty(name)
                && name != "."
                && name != ".."
                && Path.GetFileName(name) == name
                && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }
    }
}
