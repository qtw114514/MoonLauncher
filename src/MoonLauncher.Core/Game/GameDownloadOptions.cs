using System;
using MoonLauncher.Core.Http;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Game
{
    internal static class GameDownloadOptions
    {
        internal static DownloadOptions Create(SettingsStore settings)
        {
            return Create(settings, "download.gameSource");
        }

        internal static DownloadOptions Create(SettingsStore settings, string sourceModeKey)
        {
            var rules = new MirrorRules(settings);
            return new DownloadOptions
            {
                CandidateExpander = url => rules.Expand(url, ReadSourceMode(settings, sourceModeKey)),
                OfflineWait = NetWatch.CreateOfflineWait(settings),
                SpeedLimitBytesPerSecond = settings == null
                    ? (Func<int>)null
                    : () => Math.Max(0, settings.GetInt("download.speedLimitKbps", 0)) * 1024,
            };
        }

        private static string ReadSourceMode(SettingsStore settings, string sourceModeKey)
        {
            return settings == null
                ? MirrorRules.ModeMirrorFirst
                : settings.GetString(sourceModeKey, MirrorRules.ModeMirrorFirst);
        }

        internal static DownloadItem ToItem(RemoteFile file)
        {
            var item = new DownloadItem
            {
                LocalPath = file.LocalPath,
                Sha1 = file.Sha1,
                Size = file.Size,
            };
            foreach (string url in file.Urls)
            {
                item.Urls.Add(url);
            }

            return item;
        }
    }
}
