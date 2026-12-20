using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Content
{
    internal static class ModJarMeta
    {
        private const int MaxMetadataBytes = 1024 * 1024;
        private const int MaxIconBytes = 2 * 1024 * 1024;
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
            string text = ReadEntryText(zip.GetEntry(entryName), MaxMetadataBytes);
            if (text == null)
            {
                return null;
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
            item.Icon = ReadDeclaredIcon(zip, json["icon"]);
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
            item.Icon = ReadDeclaredIcon(zip, metadata == null ? null : metadata["icon"]);
            return true;
        }

        private static bool TryModsToml(ZipArchive zip, LocalModItem item, string entryName, string loader)
        {
            ZipArchiveEntry entry = zip.GetEntry(entryName);
            if (entry == null)
            {
                return false;
            }

            string text = ReadEntryText(entry, MaxMetadataBytes);
            if (text == null)
            {
                return false;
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
            item.Icon = ReadZipImage(zip, Get(values, "logoFile"));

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
            item.Icon = ReadZipImage(zip, JsonFields.String(info, "logoFile"));
            return !string.IsNullOrEmpty(item.DisplayName);
        }

        internal static byte[] ReadFallbackIcon(ZipArchive zip)
        {
            return ReadZipImage(zip, "icon.png") ?? ReadZipImage(zip, "logo.png") ?? ReadZipImage(zip, "pack.png");
        }

        internal static byte[] ReadPackIcon(ZipArchive zip)
        {
            return ReadZipImage(zip, "pack.png") ?? ReadZipImage(zip, "icon.png") ?? ReadZipImage(zip, "logo.png");
        }

        private static byte[] ReadDeclaredIcon(ZipArchive zip, JNode iconNode)
        {
            if (iconNode == null)
            {
                return null;
            }

            if (iconNode.Type == JNodeType.String)
            {
                return ReadZipImage(zip, iconNode.AsString());
            }

            if (iconNode.Type == JNodeType.Object)
            {
                string bestPath = null;
                int bestSize = -1;
                foreach (var pair in iconNode.Properties())
                {
                    string path = pair.Value == null || pair.Value.Type != JNodeType.String ? null : pair.Value.AsString();
                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }

                    int digits = 0;
                    for (int i = 0; i < pair.Key.Length; i++)
                    {
                        if (char.IsDigit(pair.Key[i]))
                        {
                            digits = digits * 10 + (pair.Key[i] - '0');
                        }
                    }

                    if (digits > bestSize)
                    {
                        bestSize = digits;
                        bestPath = path;
                    }
                }

                return ReadZipImage(zip, bestPath);
            }

            return null;
        }

        private static byte[] ReadZipImage(ZipArchive zip, string entryName)
        {
            if (string.IsNullOrWhiteSpace(entryName))
            {
                return null;
            }

            try
            {
                string normalized = entryName.Trim().TrimStart('/').Replace('\\', '/');
                ZipArchiveEntry entry = zip.GetEntry(normalized);
                if (entry == null || entry.Length <= 0 || entry.Length > MaxIconBytes)
                {
                    return null;
                }

                using (var stream = entry.Open())
                {
                    return ReadBytesBounded(stream, MaxIconBytes);
                }
            }
            catch
            {
                return null;
            }
        }

        private static JNode ParseEntry(ZipArchive zip, string entryName)
        {
            try
            {
                string text = ReadEntryText(zip.GetEntry(entryName), MaxMetadataBytes);
                return text == null ? null : JNode.Parse(text);
            }
            catch
            {
                return null;
            }
        }

        private static string ReadEntryText(ZipArchiveEntry entry, int maxBytes)
        {
            if (entry == null || entry.Length < 0 || entry.Length > maxBytes)
            {
                return null;
            }

            try
            {
                byte[] bytes;
                using (Stream stream = entry.Open())
                {
                    bytes = ReadBytesBounded(stream, maxBytes);
                }

                if (bytes == null)
                {
                    return null;
                }

                using (var memory = new MemoryStream(bytes))
                using (var reader = new StreamReader(memory))
                {
                    return reader.ReadToEnd();
                }
            }
            catch
            {
                return null;
            }
        }

        private static byte[] ReadBytesBounded(Stream stream, int maxBytes)
        {
            using (var memory = new MemoryStream())
            {
                var buffer = new byte[8192];
                int total = 0;
                int read;
                while ((read = stream.Read(buffer, 0, Math.Min(buffer.Length, maxBytes + 1 - total))) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                    {
                        return null;
                    }

                    memory.Write(buffer, 0, read);
                }

                return memory.ToArray();
            }
        }

        private static string ReadManifestVersion(ZipArchive zip)
        {
            string text = ReadEntryText(zip.GetEntry("META-INF/MANIFEST.MF"), MaxMetadataBytes);
            if (text == null)
            {
                return null;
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
