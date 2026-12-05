using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Content
{
    internal static class ModJarMeta
    {
        internal static void Read(ZipArchive zip, LocalModItem item)
        {
            if (TryFabric(zip, item))
            {
                return;
            }

            if (TryQuilt(zip, item))
            {
                return;
            }

            if (TryModsToml(zip, item, "META-INF/neoforge.mods.toml", "neoforge"))
            {
                return;
            }

            if (TryModsToml(zip, item, "META-INF/mods.toml", "forge"))
            {
                return;
            }

            TryMcmodInfo(zip, item);
        }

        internal static string ReadModId(ZipArchive zip)
        {
            JNode fabric = ParseEntry(zip, "fabric.mod.json");
            string id = fabric == null ? null : JsonFields.String(fabric, "id");
            if (!string.IsNullOrEmpty(id))
            {
                return id;
            }

            JNode quilt = ParseEntry(zip, "quilt.mod.json");
            JNode quiltLoader = quilt == null ? null : quilt["quilt_loader"];
            id = quiltLoader == null ? null : JsonFields.String(quiltLoader, "id");
            if (!string.IsNullOrEmpty(id))
            {
                return id;
            }

            id = ReadTomlModId(zip, "META-INF/neoforge.mods.toml") ?? ReadTomlModId(zip, "META-INF/mods.toml");
            if (id != null)
            {
                return id;
            }

            JNode info = ParseEntry(zip, "mcmod.info");
            if (info != null)
            {
                JNode first = info.Type == JNodeType.Array && info.Count > 0 ? info.Get(0) : info["modList"];
                if (first != null && first.Type == JNodeType.Array && first.Count > 0)
                {
                    first = first.Get(0);
                }

                if (first != null && first.Type == JNodeType.Object)
                {
                    id = JsonFields.String(first, "modid");
                }
            }

            return string.IsNullOrEmpty(id) ? null : id;
        }

        private static string ReadTomlModId(ZipArchive zip, string entryName)
        {
            ZipArchiveEntry entry = zip.GetEntry(entryName);
            if (entry == null)
            {
                return null;
            }

            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            Dictionary<string, string> values = ModsTomlReader.ReadModTable(text);
            return values == null ? null : Get(values, "modId");
        }

        private static bool TryFabric(ZipArchive zip, LocalModItem item)
        {
            JNode json = ParseEntry(zip, "fabric.mod.json");
            if (json == null)
            {
                return false;
            }

            item.Loader = "fabric";
            item.DisplayName = JsonFields.String(json, "name") ?? JsonFields.String(json, "id");
            item.Version = JsonFields.String(json, "version");
            item.Description = JsonFields.String(json, "description");
            return true;
        }

        private static bool TryQuilt(ZipArchive zip, LocalModItem item)
        {
            JNode json = ParseEntry(zip, "quilt.mod.json");
            JNode loader = json == null ? null : json["quilt_loader"];
            if (loader == null || loader.Type != JNodeType.Object)
            {
                return false;
            }

            JNode metadata = loader["metadata"];
            string modId = JsonFields.String(loader, "id");
            string name = metadata == null ? null : JsonFields.String(metadata, "name");
            if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(modId))
            {
                return false;
            }

            item.Loader = "quilt";
            item.DisplayName = name ?? modId;
            item.Version = JsonFields.String(loader, "version");
            item.Description = TrimToNull(metadata == null ? null : JsonFields.String(metadata, "description"));
            return true;
        }

        private static bool TryModsToml(ZipArchive zip, LocalModItem item, string entryName, string loader)
        {
            ZipArchiveEntry entry = zip.GetEntry(entryName);
            if (entry == null)
            {
                return false;
            }

            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            System.Collections.Generic.Dictionary<string, string> values = ModsTomlReader.ReadModTable(text);
            if (values == null)
            {
                return false;
            }

            string modId = Get(values, "modId");
            item.DisplayName = Get(values, "displayName") ?? modId;
            if (string.IsNullOrEmpty(item.DisplayName))
            {
                return false;
            }

            item.Loader = loader;
            item.Version = Get(values, "version");
            item.Description = TrimToNull(Get(values, "description"));

            if (string.IsNullOrEmpty(item.Version) || item.Version.Contains("${"))
            {
                string manifestVersion = ReadManifestVersion(zip);
                item.Version = string.IsNullOrEmpty(manifestVersion) || manifestVersion.Contains("${") ? null : manifestVersion;
            }

            return true;
        }

        private static bool TryMcmodInfo(ZipArchive zip, LocalModItem item)
        {
            JNode json = ParseEntry(zip, "mcmod.info");
            if (json == null)
            {
                return false;
            }

            JNode info = json.Type == JNodeType.Array && json.Count > 0 ? json.Get(0) : json["modList"];
            if (info != null && info.Type == JNodeType.Array && info.Count > 0)
            {
                info = info.Get(0);
            }

            if (info == null || info.Type != JNodeType.Object)
            {
                return false;
            }

            item.Loader = "forge";
            item.DisplayName = JsonFields.String(info, "name") ?? JsonFields.String(info, "modid");
            item.Version = JsonFields.String(info, "version");
            if (!string.IsNullOrEmpty(item.Version) && item.Version.Contains("${"))
            {
                item.Version = null;
            }

            item.Description = TrimToNull(JsonFields.String(info, "description"));
            return !string.IsNullOrEmpty(item.DisplayName);
        }

        private static JNode ParseEntry(ZipArchive zip, string entryName)
        {
            ZipArchiveEntry entry = zip.GetEntry(entryName);
            if (entry == null)
            {
                return null;
            }

            try
            {
                string text;
                using (var reader = new StreamReader(entry.Open()))
                {
                    text = reader.ReadToEnd();
                }

                return JNode.Parse(text);
            }
            catch
            {
                return null;
            }
        }

        private static string ReadManifestVersion(ZipArchive zip)
        {
            ZipArchiveEntry entry = zip.GetEntry("META-INF/MANIFEST.MF");
            if (entry == null)
            {
                return null;
            }

            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.Length == 0)
                {
                    break;
                }

                const string prefix = "Implementation-Version:";
                if (line.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring(prefix.Length).Trim();
                }
            }

            return null;
        }

        private static string Get(System.Collections.Generic.Dictionary<string, string> values, string key)
        {
            string value;
            return values.TryGetValue(key, out value) ? value : null;
        }

        private static string TrimToNull(string value)
        {
            if (value == null)
            {
                return null;
            }

            string trimmed = value.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }
    }
}
