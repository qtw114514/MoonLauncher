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
        // 缺省值必须与设置页显示一致，否则界面显示与启动行为对不上
        public const string DefaultIsolation = "none";

        public static bool IsIsolated(VersionLoader loader, string isolation)
        {
            return string.Equals(isolation, "all", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(isolation, "modded", StringComparison.OrdinalIgnoreCase)
                    && loader != VersionLoader.Vanilla);
        }

        // 隔离时游戏工作目录（saves/mods 的根）指向实例目录
        public static string GetGameDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (string.IsNullOrEmpty(versionId))
            {
                throw new ArgumentNullException("versionId");
            }

            return IsIsolated(loader, isolation)
                ? repo.VersionDir(versionId)
                : repo.GameDir;
        }

        public static string GetModsDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            return Path.Combine(GetGameDir(repo, versionId, loader, isolation), "mods");
        }
    }
}
