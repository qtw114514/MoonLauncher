using System;
using System.IO;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Content
{
    // 版本隔离（设置键 launch.isolation）下 mods 放哪：
    //   none    所有版本共用 .minecraft/mods
    //   modded  有加载器的版本用 versions/<id>/mods，原版仍用公共目录
    //   all     所有版本都用 versions/<id>/mods
    public static class ContentDirs
    {
        public static string GetModsDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (string.IsNullOrEmpty(versionId))
            {
                throw new ArgumentNullException("versionId");
            }

            bool isolated = string.Equals(isolation, "all", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(isolation, "modded", StringComparison.OrdinalIgnoreCase)
                    && loader != VersionLoader.Vanilla);
            return isolated
                ? Path.Combine(repo.VersionDir(versionId), "mods")
                : Path.Combine(repo.GameDir, "mods");
        }
    }
}
