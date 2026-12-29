using System;
using System.Collections.Generic;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.Manifests
{
    public static class L1ManifestParser
    {
        public static L1PluginManifest Parse(string json)
        {
            JNode root = ManifestJson.Object(ManifestJson.Parse(json), "manifest");
            ManifestJson.Fields(root, "manifest",
                new[] { "schema", "id", "version", "kind", "entry", "sha256" },
                new[] { "signature", "protocol", "permissions", "widgets" });
            if (ManifestJson.Integer(root["schema"], "manifest.schema") != 1
                || ManifestJson.String(root["kind"], "manifest.kind", 8) != "l1")
            {
                throw new PluginManifestException("unsupported L1 manifest schema or kind");
            }

            string id = ManifestValidation.Id(ManifestJson.String(root["id"], "manifest.id", 64), "manifest.id");
            string version = ManifestValidation.Version(ManifestJson.String(root["version"], "manifest.version", 64), "manifest.version");
            string entry = ManifestValidation.Entry(ManifestJson.String(root["entry"], "manifest.entry", 255));
            string hash = ManifestValidation.Hash(ManifestJson.String(root["sha256"], "manifest.sha256", 64), "manifest.sha256");
            int protocol = root["protocol"] == null ? 1 : ManifestJson.Integer(root["protocol"], "manifest.protocol");
            if (protocol != 1)
            {
                throw new PluginManifestException("unsupported L1 protocol version: " + protocol);
            }

            L1PluginSignature signature = ParseSignature(root["signature"]);
            return new L1PluginManifest(id, version, entry, hash, signature, protocol,
                ManifestValidation.Permissions(root["permissions"], "manifest.permissions"),
                ParseWidgets(root["widgets"]));
        }

        private static List<L0WidgetPrimitive> ParseWidgets(JNode node)
        {
            var result = new List<L0WidgetPrimitive>();
            if (node == null)
            {
                return result;
            }

            ManifestJson.Array(node, "manifest.widgets");
            if (node.Count == 0 || node.Count > 32)
            {
                throw new PluginManifestException("manifest.widgets must contain between 1 and 32 items");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < node.Count; i++)
            {
                string path = "manifest.widgets[" + i + "]";
                JNode item = node.Get(i);
                ManifestJson.Fields(item, path, new[] { "type", "id" }, new[] { "title", "description", "icon" });
                if (ManifestJson.String(item["type"], path + ".type", 16) != "widget")
                {
                    throw new PluginManifestException(path + ".type must be widget");
                }

                string id = ManifestValidation.Id(ManifestJson.String(item["id"], path + ".id", 64), path + ".id");
                string title = item["title"] == null ? string.Empty : ManifestJson.String(item["title"], path + ".title", 256);
                string description = item["description"] == null ? string.Empty : ManifestJson.String(item["description"], path + ".description", 1024);
                string icon = item["icon"] == null ? string.Empty : ManifestValidation.KeyName(ManifestJson.String(item["icon"], path + ".icon", 128), path + ".icon");
                var widget = new L0WidgetPrimitive(id, title, description, icon);
                if (!seen.Add(widget.Id))
                {
                    throw new PluginManifestException(path + " duplicates widget " + widget.Id);
                }

                result.Add(widget);
            }

            return result;
        }

        private static L1PluginSignature ParseSignature(JNode node)
        {
            if (node == null)
            {
                return null;
            }

            ManifestJson.Fields(node, "manifest.signature", new[] { "algorithm", "keyId", "value" }, new string[0]);
            if (ManifestJson.String(node["algorithm"], "manifest.signature.algorithm", 16) != "rsa-sha256")
            {
                throw new PluginManifestException("unsupported plugin signature algorithm");
            }

            string keyId = ManifestValidation.KeyName(ManifestJson.String(node["keyId"], "manifest.signature.keyId", 128), "manifest.signature.keyId");
            string value = ManifestJson.String(node["value"], "manifest.signature.value", 8192);
            try
            {
                Convert.FromBase64String(value);
            }
            catch (FormatException ex)
            {
                throw new PluginManifestException("manifest.signature.value is not base64", ex);
            }

            return new L1PluginSignature(keyId, value);
        }
    }
}
