using System;
using System.Collections.Generic;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Content
{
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
                var loaders = new List<VersionLoader>();
                if (file.Loaders.Count == 0)
                {
                    loaders.Add(VersionLoader.Vanilla);
                }
                else
                {
                    for (int l = 0; l < file.Loaders.Count; l++)
                    {
                        VersionLoader parsed = ParseLoader(file.Loaders[l]);
                        if (!loaders.Contains(parsed))
                        {
                            loaders.Add(parsed);
                        }
                    }
                }

                var versions = new List<string>();
                if (file.GameVersions.Count == 0)
                {
                    versions.Add(null);
                }
                else
                {
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int v = 0; v < file.GameVersions.Count; v++)
                    {
                        string mc = file.GameVersions[v];
                        if (seen.Add(mc ?? string.Empty))
                        {
                            versions.Add(mc);
                        }
                    }
                }

                for (int l = 0; l < loaders.Count; l++)
                {
                    for (int v = 0; v < versions.Count; v++)
                    {
                        string key = (int)loaders[l] + "|" + (versions[v] ?? string.Empty);
                        VersionGroup group;
                        if (!byKey.TryGetValue(key, out group))
                        {
                            group = new VersionGroup(loaders[l], versions[v]);
                            byKey.Add(key, group);
                            groups.Add(group);
                        }

                        group.Items.Add(new VersionPickerItem(file));
                    }
                }
            }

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
                case "optifine": return VersionLoader.OptiFine;
                case "liteloader": return VersionLoader.LiteLoader;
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
                case VersionLoader.LiteLoader: return L.Versions.LoaderLiteLoader;
                default: return L.Versions.LoaderVanilla;
            }
        }
    }
}
