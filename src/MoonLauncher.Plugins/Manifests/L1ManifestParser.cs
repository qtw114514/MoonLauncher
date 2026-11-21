using System;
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
                new[] { "signature" });
            if (ManifestJson.Integer(root["schema"], "manifest.schema") != 1
                || ManifestJson.String(root["kind"], "manifest.kind", 8) != "l1")
            {
                throw new PluginManifestException("unsupported L1 manifest schema or kind");
            }

            string id = ManifestValidation.Id(ManifestJson.String(root["id"], "manifest.id", 64), "manifest.id");
            string version = ManifestValidation.Version(ManifestJson.String(root["version"], "manifest.version", 64), "manifest.version");
            string entry = ManifestValidation.Entry(ManifestJson.String(root["entry"], "manifest.entry", 255));
            string hash = ManifestValidation.Hash(ManifestJson.String(root["sha256"], "manifest.sha256", 64), "manifest.sha256");
            L1PluginSignature signature = ParseSignature(root["signature"]);
            return new L1PluginManifest(id, version, entry, hash, signature);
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
