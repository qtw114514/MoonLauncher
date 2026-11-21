using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Content
{
    // 数据包（datapack）管理：校验、安装到存档、列出
    public static class Datapacks
    {
        // pack.mcmeta 必须在 zip 根目录
        public static bool IsValidPack(string zipPath)
        {
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(zipPath))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (string.Equals(entry.FullName, "pack.mcmeta", StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
            }

            return false;
        }

        // worldDir 传 saves/<存档> 目录；返回安装后的文件路径
        public static string Install(string zipPath, string worldDir)
        {
            if (string.IsNullOrEmpty(zipPath))
            {
                throw new ArgumentNullException("zipPath");
            }

            if (string.IsNullOrEmpty(worldDir))
            {
                throw new ArgumentNullException("worldDir");
            }

            if (!IsValidPack(zipPath))
            {
                throw new InvalidOperationException(L.Content.Datapack.Invalid);
            }

            string targetDir = Path.Combine(worldDir, "datapacks");
            Directory.CreateDirectory(targetDir);
            string target = Path.Combine(targetDir, Path.GetFileName(zipPath));
            File.Copy(zipPath, target, true);
            return target;
        }

        // 存档 id 就是 saves 下的目录名；不读 level.dat，目录损坏的存档也要能列出来
        public static List<string> ListWorlds(string gameDir)
        {
            var worlds = new List<string>();
            if (string.IsNullOrEmpty(gameDir))
            {
                return worlds;
            }

            // 存档 id 就是 saves 下的目录名；不读 level.dat，目录损坏的存档也要能列出来
            string savesDir = Path.Combine(gameDir, "saves");
            if (!Directory.Exists(savesDir))
            {
                return worlds;
            }

            foreach (string dir in Directory.GetDirectories(savesDir))
            {
                worlds.Add(Path.GetFileName(dir));
            }

            worlds.Sort(StringComparer.OrdinalIgnoreCase);
            return worlds;
        }

        public static List<string> ListInstalled(string worldDir)
        {
            var packs = new List<string>();
            if (string.IsNullOrEmpty(worldDir))
            {
                return packs;
            }

            string datapacksDir = Path.Combine(worldDir, "datapacks");
            if (!Directory.Exists(datapacksDir))
            {
                return packs;
            }

            foreach (string file in Directory.GetFiles(datapacksDir))
            {
                if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    packs.Add(Path.GetFileName(file));
                }
            }

            packs.Sort(StringComparer.OrdinalIgnoreCase);
            return packs;
        }
    }
}
