using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.Packaging
{
    public static class MlpPackageBuilder
    {
        public static MlpPackage Pack(string sourceDirectory, string outputPath, RSA signingKey = null, string keyId = null)
        {
            if (sourceDirectory == null)
            {
                throw new ArgumentNullException("sourceDirectory");
            }

            if (outputPath == null)
            {
                throw new ArgumentNullException("outputPath");
            }

            string root = Path.GetFullPath(sourceDirectory);
            if (!Directory.Exists(root))
            {
                throw new DirectoryNotFoundException("package source directory was not found: " + root);
            }

            if ((signingKey == null) != string.IsNullOrEmpty(keyId))
            {
                throw new ArgumentException("signing key and key id must be supplied together");
            }

            string manifestFile = FindManifest(root);
            string manifestText = File.ReadAllText(manifestFile, Encoding.UTF8);
            string kind = DetectKind(manifestText);
            string id;
            string version;
            string entryName = null;
            if (kind == "l0")
            {
                L0PluginManifest manifest = L0ManifestParser.Parse(manifestText);
                id = manifest.Id;
                version = manifest.Version;
            }
            else
            {
                L1PluginManifest manifest = L1ManifestParser.Parse(manifestText);
                id = manifest.Id;
                version = manifest.Version;
                entryName = manifest.Entry;
            }

            string outputFull = Path.GetFullPath(outputPath);
            var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace(Path.DirectorySeparatorChar, '/');
                if (string.Equals(path, outputFull, StringComparison.OrdinalIgnoreCase)
                    || relative == "hashes.json" || relative == "signature.json"
                    || relative.Split('/').Any(segment => segment == "bin" || segment == "obj"))
                {
                    continue;
                }

                if (string.Equals(path, manifestFile, StringComparison.OrdinalIgnoreCase))
                {
                    relative = "manifest.json";
                }

                string safeName = MlpPackage.ValidateEntryName(relative);
                if (files.Count >= MlpPackage.MaximumEntries - 2)
                {
                    throw new WidgetPackageException("entries", "package has too many files");
                }

                byte[] content = File.ReadAllBytes(path);
                if (content.Length == 0 || content.Length > MlpPackage.MaximumEntryBytes)
                {
                    throw new WidgetPackageException("entry-size", "package file has an invalid size: " + safeName);
                }

                files.Add(safeName, content);
            }

            if (entryName != null)
            {
                byte[] entryBytes;
                if (!files.TryGetValue(entryName, out entryBytes))
                {
                    throw new WidgetPackageException("missing-entry", "entry assembly was not found in package source: " + entryName);
                }

                string hash = MlpPackage.Sha256Hex(entryBytes);
                JNode manifestNode = JNode.Parse(manifestText);
                manifestNode["sha256"] = JNode.CreateString(hash);
                files["manifest.json"] = new UTF8Encoding(false).GetBytes(manifestNode.Serialize());
                L1ManifestParser.Parse(files["manifest.json"].Length > 0
                    ? Encoding.UTF8.GetString(files["manifest.json"]) : string.Empty);
            }
            else
            {
                files["manifest.json"] = new UTF8Encoding(false).GetBytes(manifestText.TrimStart('\uFEFF'));
            }

            var hashes = JNode.CreateObject();
            hashes["schema"] = JNode.CreateNumber(1);
            var map = JNode.CreateObject();
            foreach (KeyValuePair<string, byte[]> pair in files)
            {
                if (kind == "l0")
                {
                    MlpPackage.RejectExecutable(pair.Key, pair.Value);
                }

                map[pair.Key] = JNode.CreateString(MlpPackage.Sha256Hex(pair.Value));
            }

            hashes["files"] = map;
            byte[] hashesBytes = new UTF8Encoding(false).GetBytes(hashes.Serialize());
            files["hashes.json"] = hashesBytes;
            if (signingKey != null)
            {
                byte[] signature = signingKey.SignData(MlpPackage.SigningPayload(id, version, hashesBytes),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var signatureNode = JNode.CreateObject();
                signatureNode["schema"] = JNode.CreateNumber(1);
                signatureNode["algorithm"] = JNode.CreateString("rsa-sha256");
                signatureNode["keyId"] = JNode.CreateString(keyId);
                signatureNode["value"] = JNode.CreateString(Convert.ToBase64String(signature));
                files["signature.json"] = new UTF8Encoding(false).GetBytes(signatureNode.Serialize());
            }

            Directory.CreateDirectory(Path.GetDirectoryName(outputFull));
            string temp = outputFull + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    foreach (KeyValuePair<string, byte[]> pair in files)
                    {
                        ZipArchiveEntry entry = archive.CreateEntry(pair.Key, CompressionLevel.Optimal);
                        entry.LastWriteTime = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
                        using (Stream target = entry.Open())
                        {
                            target.Write(pair.Value, 0, pair.Value.Length);
                        }
                    }
                }

                if (File.Exists(outputFull))
                {
                    File.Delete(outputFull);
                }

                File.Move(temp, outputFull);
            }
            catch
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }

                throw;
            }

            return MlpPackage.Read(outputFull);
        }

        private static string FindManifest(string root)
        {
            string direct = Path.Combine(root, "manifest.json");
            if (File.Exists(direct))
            {
                return direct;
            }

            foreach (string candidate in new[] { "widget.json", "plugin.json" })
            {
                string path = Path.Combine(root, candidate);
                if (File.Exists(path))
                {
                    return path;
                }
            }

            throw new WidgetPackageException("manifest", "source directory must contain manifest.json, widget.json or plugin.json");
        }

        private static string DetectKind(string manifestText)
        {
            try
            {
                JNode node = JNode.Parse(manifestText.TrimStart('\uFEFF'));
                return node != null && node.Type == JNodeType.Object && node["kind"] != null
                    && node["kind"].Type == JNodeType.String ? node["kind"].AsString() : null;
            }
            catch (Exception ex)
            {
                throw new WidgetPackageException("manifest", "manifest is not valid JSON", ex);
            }
        }
    }
}
