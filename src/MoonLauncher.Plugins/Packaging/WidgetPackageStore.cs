using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Settings;
using MoonLauncher.Core.Updates;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.Packaging
{
    public sealed class WidgetPackageStore
    {
        private readonly string _rootDirectory;
        private readonly Settings _settings;

        public WidgetPackageStore(string rootDirectory, Settings settings)
        {
            if (string.IsNullOrEmpty(rootDirectory))
            {
                throw new ArgumentNullException("rootDirectory");
            }

            _rootDirectory = rootDirectory;
            _settings = settings ?? throw new ArgumentNullException("settings");
        }

        public string PackagesDirectory
        {
            get { return Path.Combine(_rootDirectory, "Packages"); }
        }

        public void AddTrustedKey(string keyId, RSA publicKey)
        {
            if (string.IsNullOrEmpty(keyId) || publicKey == null)
            {
                throw new ArgumentNullException(string.IsNullOrEmpty(keyId) ? "keyId" : "publicKey");
            }

            ManifestValidation.KeyName(keyId, "keyId");
            JNode root = LoadKeyStore();
            root["keys"][keyId] = JNode.CreateString(publicKey.ToXmlString(false));
            SaveKeyStore(root);
        }

        public string AddTrustedKeySource(string keyId, string source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                throw new ArgumentException("public key source is required", "source");
            }

            string trimmed = source.Trim();
            string xml = File.Exists(trimmed) ? File.ReadAllText(trimmed) : trimmed;
            using (RSA rsa = RSA.Create())
            {
                rsa.FromXmlString(xml);
                string effectiveKeyId = string.IsNullOrWhiteSpace(keyId)
                    ? "key.k" + FeedSignature.Fingerprint(rsa.ToXmlString(false)).ToLowerInvariant()
                    : keyId;
                AddTrustedKey(effectiveKeyId, rsa);
                return effectiveKeyId;
            }
        }

        public RSA GetTrustedKey(string keyId)
        {
            JNode node = LoadKeyStore()["keys"][keyId];
            if (node == null || node.Type != JNodeType.String)
            {
                return null;
            }

            var rsa = RSA.Create();
            rsa.FromXmlString(node.AsString());
            return rsa;
        }

        public IReadOnlyList<string> TrustedKeyIds()
        {
            var list = new List<string>();
            foreach (var pair in LoadKeyStore()["keys"].Properties())
            {
                list.Add(pair.Key);
            }

            list.Sort(StringComparer.Ordinal);
            return list;
        }

        public MlpPackage Verify(string mlpPath)
        {
            MlpPackage unsigned = MlpPackage.Read(mlpPath);
            RSA key = unsigned.IsSigned ? GetTrustedKey(unsigned.SignatureKeyId) : null;
            return MlpPackage.Read(mlpPath, key, unsigned.Kind == "l1");
        }

        public MlpPackage Install(string mlpPath, IEnumerable<string> grantedDomains, bool allowUnsigned = false)
        {
            MlpPackage unsigned = MlpPackage.Read(mlpPath);
            RSA key = unsigned.IsSigned ? GetTrustedKey(unsigned.SignatureKeyId) : null;
            MlpPackage package = MlpPackage.Read(mlpPath, key, unsigned.Kind == "l1" && !allowUnsigned);
            var granted = new HashSet<string>(grantedDomains ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var effective = new List<string>();
            var missing = new List<string>();
            if (package.Kind == "l0")
            {
                foreach (string host in package.L0.Hosts)
                {
                    if (!granted.Contains(host))
                    {
                        if (!missing.Contains(host))
                        {
                            missing.Add(host);
                        }
                    }
                    else
                    {
                        effective.Add(host);
                    }
                }

                if (missing.Count > 0)
                {
                    throw new WidgetPackageException("permission", "network hosts were not granted", missing);
                }
            }
            else
            {
                foreach (WidgetPermission permission in package.L1.Permissions)
                {
                    if (permission.Type == "network" && !granted.Contains(permission.Domain))
                    {
                        if (!missing.Contains(permission.Domain))
                        {
                            missing.Add(permission.Domain);
                        }
                    }
                    else
                    {
                        effective.Add(permission.Domain);
                    }
                }

                if (missing.Count > 0)
                {
                    throw new WidgetPackageException("permission", "network permission was not granted", missing);
                }
            }

            string target = Path.Combine(PackagesDirectory, package.Id, package.Version);
            if (Directory.Exists(target))
            {
                throw new InvalidOperationException("widget package version is already installed: " + package.Id + " " + package.Version);
            }

            string staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                package.ExtractTo(staging);
                string parent = Path.GetDirectoryName(target);
                Directory.CreateDirectory(parent);
                Directory.Move(staging, target);
            }
            catch
            {
                TryDeleteDirectory(staging);
                throw;
            }

            _settings.Set(GrantedKey(package.Id, package.Version), string.Join(",", effective.ToArray()));
            _settings.Set(ActiveKey(package.Id), package.Version);
            _settings.SaveNow();
            return package;
        }

        public MlpPackage GetActive(string pluginId)
        {
            string version = _settings.GetString(ActiveKey(pluginId), string.Empty);
            if (string.IsNullOrEmpty(version))
            {
                return null;
            }

            string manifestPath = Path.Combine(PackagesDirectory, pluginId, version, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                return null;
            }

            return MlpPackage.ReadDirectory(Path.Combine(PackagesDirectory, pluginId, version));
        }

        public IReadOnlyList<string> GrantedDomains(string pluginId, string version)
        {
            string raw = _settings.GetString(GrantedKey(pluginId, version), string.Empty);
            return raw.Length == 0
                ? new string[0]
                : raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public void Uninstall(string pluginId)
        {
            string directory = Path.Combine(PackagesDirectory, pluginId);
            var versions = new HashSet<string>(StringComparer.Ordinal);
            if (Directory.Exists(directory))
            {
                foreach (string child in Directory.GetDirectories(directory))
                {
                    versions.Add(Path.GetFileName(child));
                }

                Directory.Delete(directory, true);
            }

            foreach (string version in versions)
            {
                _settings.Remove(GrantedKey(pluginId, version));
            }

            var grantPaths = new List<string>();
            CollectGrantPaths(_settings.GetNode("plugins." + pluginId), new List<string>(), grantPaths);
            foreach (string path in grantPaths)
            {
                _settings.Remove("plugins." + pluginId + "." + path);
            }

            _settings.Remove(ActiveKey(pluginId));
            _settings.SaveNow();
        }

        private static void CollectGrantPaths(JNode node, List<string> prefix, List<string> results)
        {
            if (node == null || node.Type != JNodeType.Object)
            {
                return;
            }

            foreach (var pair in node.Properties())
            {
                prefix.Add(pair.Key);
                if (pair.Key == "grantedDomains")
                {
                    results.Add(string.Join(".", prefix.ToArray()));
                }
                else
                {
                    CollectGrantPaths(pair.Value, prefix, results);
                }

                prefix.RemoveAt(prefix.Count - 1);
            }
        }

        public L1PluginManifest PrepareL1Load(string pluginId, out string assemblyPath)
        {
            MlpPackage package = GetActive(pluginId);
            if (package == null || package.Kind != "l1")
            {
                throw new KeyNotFoundException("installed L1 package was not found: " + pluginId);
            }

            L1PluginManifest manifest = package.L1;
            var allowed = new HashSet<string>(GrantedDomains(pluginId, manifest.Version), StringComparer.Ordinal);
            var effective = manifest.Permissions.Where(p => p.Type == "network" && allowed.Contains(p.Domain)).ToArray();
            manifest = new L1PluginManifest(manifest.Id, manifest.Version, manifest.Entry, manifest.Sha256,
                manifest.Signature, manifest.Protocol, effective, manifest.Widgets);
            assemblyPath = Path.Combine(PackagesDirectory, pluginId, manifest.Version, manifest.Entry);
            return manifest;
        }

        public static string ActiveKey(string pluginId)
        {
            return "plugins." + pluginId + ".activeVersion";
        }

        public static string GrantedKey(string pluginId, string version)
        {
            return "plugins." + pluginId + "." + version + ".grantedDomains";
        }

        private JNode LoadKeyStore()
        {
            string path = KeyStorePath();
            if (!File.Exists(path))
            {
                var empty = JNode.CreateObject();
                empty["schema"] = JNode.CreateNumber(1);
                empty["keys"] = JNode.CreateObject();
                return empty;
            }

            JNode root = ManifestJson.Object(ManifestJson.Parse(File.ReadAllText(path)), "trustedKeys");
            ManifestJson.Fields(root, "trustedKeys", new[] { "schema", "keys" }, new string[0]);
            ManifestJson.Object(root["keys"], "trustedKeys.keys");
            return root;
        }

        private void SaveKeyStore(JNode root)
        {
            Directory.CreateDirectory(_rootDirectory);
            string path = KeyStorePath();
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, root.Serialize());
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(temp, path);
        }

        private string KeyStorePath()
        {
            return Path.Combine(_rootDirectory, "trusted-keys.json");
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (IOException)
            {
            }
        }
    }
}
