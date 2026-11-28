using System;
using System.Collections.Generic;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Content
{
    // 详情页版本分组：加载器 + MC 版本；提供者已按发布时间倒序返回，组内保持原顺序
    public sealed class VersionGroup
    {
        private VersionGroup(VersionLoader loader, string mcVersion)
        {
            Loader = loader;
            McVersion = mcVersion;
            Title = mcVersion == null ? LoaderText(loader) : LoaderText(loader) + " " + mcVersion;
            Items = new List<VersionPickerItem>();
        }

        public string Title { get; private set; }
        public VersionLoader Loader { get; private set; }
        public string McVersion { get; private set; }
        public IList<VersionPickerItem> Items { get; private set; }

        public static IList<VersionGroup> Build(IList<ProjectFileEntry> files, ContentTarget target)
        {
            var groups = new List<VersionGroup>();
            var byKey = new Dictionary<string, VersionGroup>(StringComparer.Ordinal);
            for (int i = 0; i < files.Count; i++)
            {
                ProjectFileEntry file = files[i];
                VersionLoader loader = ParseLoader(file.Loaders.Count > 0 ? file.Loaders[0] : null);
                string mc = file.GameVersions.Count > 0 ? file.GameVersions[0] : null;
                string key = (int)loader + "|" + (mc ?? string.Empty);
                VersionGroup group;
                if (!byKey.TryGetValue(key, out group))
                {
                    group = new VersionGroup(loader, mc);
                    byKey.Add(key, group);
                    groups.Add(group);
                }

                group.Items.Add(new VersionPickerItem(file));
            }

            // 当前实例的加载器 + MC 版本匹配的组置顶，减少翻找
            if (target != null)
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    if (groups[i].Loader == target.Loader
                        && string.Equals(groups[i].McVersion, target.McVersion, StringComparison.OrdinalIgnoreCase))
                    {
                        VersionGroup match = groups[i];
                        groups.RemoveAt(i);
                        groups.Insert(0, match);
                        break;
                    }
                }
            }

            return groups;
        }

        private static VersionLoader ParseLoader(string value)
        {
            if (value == null)
            {
                return VersionLoader.Vanilla;
            }

            switch (value.ToLowerInvariant())
            {
                case "forge": return VersionLoader.Forge;
                case "neoforge": return VersionLoader.NeoForge;
                case "fabric": return VersionLoader.Fabric;
                case "quilt": return VersionLoader.Quilt;
                default: return VersionLoader.Vanilla;
            }
        }

        private static string LoaderText(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge: return L.Versions.LoaderForge;
                case VersionLoader.NeoForge: return L.Versions.LoaderNeoForge;
                case VersionLoader.Fabric: return L.Versions.LoaderFabric;
                case VersionLoader.Quilt: return L.Versions.LoaderQuilt;
                case VersionLoader.OptiFine: return L.Versions.LoaderOptiFine;
                default: return L.Versions.LoaderVanilla;
            }
        }
    }
}
