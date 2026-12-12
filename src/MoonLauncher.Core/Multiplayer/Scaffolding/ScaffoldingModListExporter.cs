using System;
using System.Collections.Generic;
using System.Text;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    public interface IScaffoldingModListExporter
    {
        ScaffoldingModListPayload Export(GameRepo repo, InstalledVersion version, string isolation);
    }

    public sealed class ScaffoldingModListExporter : IScaffoldingModListExporter
    {
        public const string DefaultFileName = "mod-list.json";

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public ScaffoldingModListPayload Export(GameRepo repo, InstalledVersion version, string isolation)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (version == null)
            {
                throw new ArgumentNullException("version");
            }

            List<LocalModItem> mods = LocalContent.Scan(ContentDirs.GetModsDir(repo, version.Id, version.Loader, isolation));
            if (mods.Count > ScaffoldingManifestProtocol.MaxModEntries)
            {
                throw TooLarge();
            }

            JNode root = JNode.CreateArray();
            for (int i = 0; i < mods.Count; i++)
            {
                LocalModItem mod = mods[i];
                JNode item = JNode.CreateObject();
                item["file_name"] = JNode.CreateString(CheckedString(mod.FileName));
                item["name"] = JNode.CreateString(CheckedString(mod.DisplayName));
                item["version"] = JNode.CreateString(CheckedString(mod.Version));
                item["loader"] = JNode.CreateString(CheckedString(mod.Loader));
                item["enabled"] = JNode.CreateBool(mod.Enabled);
                item["size"] = JNode.CreateNumber(mod.Size);
                root.Add(item);
            }

            byte[] bytes = Utf8NoBom.GetBytes(root.Serialize());
            if (bytes.Length > ScaffoldingManifestProtocol.MaxManifestBytes)
            {
                throw TooLarge();
            }

            return new ScaffoldingModListPayload
            {
                FileName = DefaultFileName,
                RawBytes = bytes,
            };
        }

        private static string CheckedString(string value)
        {
            string normalized = value ?? string.Empty;
            if (ScaffoldingManifestProtocol.CountUnicodeScalars(normalized) > ScaffoldingManifestProtocol.MaxJsonStringChars)
            {
                throw TooLarge();
            }

            return normalized;
        }

        private static MultiplayerException TooLarge()
        {
            return new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.PayloadTooLarge);
        }
    }
}
