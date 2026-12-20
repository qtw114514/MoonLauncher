using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Updates;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.Packaging
{
    public sealed class MlpPackage
    {
        public const int MaximumArchiveBytes = 32 * 1024 * 1024;
        public const int MaximumEntryBytes = 32 * 1024 * 1024;
        public const int MaximumTotalUncompressedBytes = 64 * 1024 * 1024;
        public const int MaximumEntries = 128;
        private const long MaximumCompressionRatio = 200;
        private const int RatioCheckThresholdBytes = 64 * 1024;

        private readonly Dictionary<string, byte[]> _files;

        private MlpPackage(string kind, string id, string version, L0PluginManifest l0, L1PluginManifest l1,
            Dictionary<string, byte[]> files, bool isSigned, string signatureKeyId, bool signatureVerified)
        {
            Kind = kind;
            Id = id;
            Version = version;
            L0 = l0;
            L1 = l1;
            _files = files;
            IsSigned = isSigned;
            SignatureKeyId = signatureKeyId;
            SignatureVerified = signatureVerified;
        }

        public string Kind { get; private set; }

        public string Id { get; private set; }

        public string Version { get; private set; }

        public L0PluginManifest L0 { get; private set; }

        public L1PluginManifest L1 { get; private set; }

        public bool IsSigned { get; private set; }

        public string SignatureKeyId { get; private set; }

        public bool SignatureVerified { get; private set; }

        public IReadOnlyDictionary<string, byte[]> Files
        {
            get { return _files; }
        }

        public static MlpPackage Read(string path, RSA trustedKey = null, bool requireTrustedSignature = false)
        {
            if (path == null)
            {
                throw new ArgumentNullException("path");
            }

            var info = new FileInfo(path);
            if (!info.Exists)
            {
                throw new WidgetPackageException("missing", "package file was not found: " + path);
            }

            if (info.Length <= 0 || info.Length > MaximumArchiveBytes)
            {
                throw new WidgetPackageException("size", "package exceeds the 32 MiB archive limit");
            }

            using (FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                return Read(stream, trustedKey, requireTrustedSignature);
            }
        }

        public static MlpPackage Read(Stream stream, RSA trustedKey = null, bool requireTrustedSignature = false)
        {
            ZipArchive archive;
            try
            {
                archive = new ZipArchive(stream, ZipArchiveMode.Read, false);
            }
            catch (Exception ex)
            {
                throw new WidgetPackageException("corrupt", "package is not a valid ZIP archive", ex);
            }

            using (archive)
            {
                if (archive.Entries.Count == 0 || archive.Entries.Count > MaximumEntries)
                {
                    throw new WidgetPackageException("entries", "package entry count is outside 1..128");
                }

                var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                var folded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long totalUncompressed = 0;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string name = ValidateEntryName(entry.FullName);
                    if (!folded.Add(name))
                    {
                        throw new WidgetPackageException("duplicate", "duplicate package entry: " + name);
                    }

                    if (entry.Length <= 0 || entry.Length > MaximumEntryBytes)
                    {
                        throw new WidgetPackageException("entry-size", "package entry has an invalid size: " + name);
                    }

                    totalUncompressed += entry.Length;
                    if (totalUncompressed > MaximumTotalUncompressedBytes)
                    {
                        throw new WidgetPackageException("bomb", "package uncompressed size exceeds 64 MiB");
                    }

                    if (entry.Length >= RatioCheckThresholdBytes && entry.CompressedLength > 0
                        && entry.Length / entry.CompressedLength > MaximumCompressionRatio)
                    {
                        throw new WidgetPackageException("bomb", "package entry compression ratio is suspicious: " + name);
                    }

                    files.Add(name, ReadBounded(entry, name));
                }

                byte[] hashesBytes = RequireFile(files, "hashes.json");
                VerifyHashes(hashesBytes, files);
                byte[] manifestBytes = RequireFile(files, "manifest.json");
                string manifestText = DecodeUtf8(manifestBytes, "manifest.json");
                string kind = DetectKind(manifestText);
                L0PluginManifest l0 = null;
                L1PluginManifest l1 = null;
                string id;
                string version;
                if (kind == "l0")
                {
                    l0 = L0ManifestParser.Parse(manifestText);
                    id = l0.Id;
                    version = l0.Version;
                }
                else if (kind == "l1")
                {
                    l1 = L1ManifestParser.Parse(manifestText);
                    id = l1.Id;
                    version = l1.Version;
                }
                else
                {
                    throw new WidgetPackageException("manifest", "manifest kind must be l0 or l1");
                }

                if (kind == "l0")
                {
                    foreach (KeyValuePair<string, byte[]> pair in files)
                    {
                        RejectExecutable(pair.Key, pair.Value);
                    }
                }
                else
                {
                    RequireFile(files, l1.Entry);
                    if (!string.Equals(Sha256Hex(files[l1.Entry]), l1.Sha256, StringComparison.Ordinal))
                    {
                        throw new WidgetPackageException("hash", "entry assembly does not match manifest.sha256");
                    }
                }

                bool signed = files.ContainsKey("signature.json");
                string keyId = null;
                bool verified = false;
                if (signed)
                {
                    keyId = VerifySignature(files["signature.json"], id, version, hashesBytes, trustedKey);
                    verified = trustedKey != null;
                }

                if (requireTrustedSignature && (!signed || !verified))
                {
                    throw new WidgetPackageException("signature", "L1 package requires a valid signature from a trusted key");
                }

                return new MlpPackage(kind, id, version, l0, l1, files, signed, keyId, verified);
            }
        }

        public static MlpPackage ReadDirectory(string directory)
        {
            string manifestPath = Path.Combine(directory, "manifest.json");
            string hashesPath = Path.Combine(directory, "hashes.json");
            if (!File.Exists(manifestPath) || !File.Exists(hashesPath))
            {
                throw new WidgetPackageException("missing-entry", "installed package is incomplete: " + directory);
            }

            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            {
                string relative = path.Substring(directory.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace(Path.DirectorySeparatorChar, '/');
                if (relative == "hashes.json" || relative == "signature.json"
                    || relative.StartsWith("data/", StringComparison.Ordinal))
                {
                    continue;
                }

                files.Add(ValidateEntryName(relative), File.ReadAllBytes(path));
            }

            byte[] hashesBytes = File.ReadAllBytes(hashesPath);
            VerifyHashes(hashesBytes, files);
            files["hashes.json"] = hashesBytes;
            string manifestText = DecodeUtf8(files["manifest.json"], "manifest.json");
            string kind = DetectKind(manifestText);
            L0PluginManifest l0 = kind == "l0" ? L0ManifestParser.Parse(manifestText) : null;
            L1PluginManifest l1 = kind == "l1" ? L1ManifestParser.Parse(manifestText) : null;
            string id = l0 != null ? l0.Id : l1?.Id;
            string version = l0 != null ? l0.Version : l1?.Version;
            if (id == null)
            {
                throw new WidgetPackageException("manifest", "installed manifest kind must be l0 or l1");
            }

            return new MlpPackage(kind, id, version, l0, l1, files, false, null, false);
        }

        public void ExtractTo(string directory)
        {
            if (directory == null)
            {
                throw new ArgumentNullException("directory");
            }

            string root = Path.GetFullPath(directory);
            Directory.CreateDirectory(root);
            foreach (KeyValuePair<string, byte[]> pair in _files)
            {
                string target = Path.GetFullPath(Path.Combine(root, pair.Key.Replace('/', Path.DirectorySeparatorChar)));
                string prefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    ? root : root + Path.DirectorySeparatorChar;
                if (!target.StartsWith(prefix, StringComparison.Ordinal))
                {
                    throw new WidgetPackageException("traversal", "entry escapes target directory: " + pair.Key);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target, pair.Value);
            }
        }

        public static string Sha256Hex(byte[] bytes)
        {
            return FeedSignature.Hex(SHA256.Create().ComputeHash(bytes));
        }

        public static string ValidateEntryName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 240 || name[0] == '/' || name[0] == '\\'
                || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0 || name.IndexOf('\0') >= 0
                || Path.IsPathRooted(name))
            {
                throw new WidgetPackageException("traversal", "invalid package entry path: " + name);
            }

            string[] segments = name.Split('/');
            foreach (string segment in segments)
            {
                if (segment.Length == 0 || segment == "." || segment == ".."
                    || segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal)
                    || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    throw new WidgetPackageException("traversal", "unsafe package entry path: " + name);
                }
            }

            return name;
        }

        internal static byte[] SigningPayload(string id, string version, byte[] hashesBytes)
        {
            byte[] prefix = Encoding.UTF8.GetBytes("MoonLauncher-Mlp-v1\n" + id + "\n" + version + "\n");
            var payload = new byte[prefix.Length + hashesBytes.Length];
            Buffer.BlockCopy(prefix, 0, payload, 0, prefix.Length);
            Buffer.BlockCopy(hashesBytes, 0, payload, prefix.Length, hashesBytes.Length);
            return payload;
        }

        private static byte[] ReadBounded(ZipArchiveEntry entry, string name)
        {
            using (Stream input = entry.Open())
            using (var output = new MemoryStream((int)entry.Length))
            {
                var buffer = new byte[8192];
                int total = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > MaximumEntryBytes)
                    {
                        throw new WidgetPackageException("bomb", "package entry expands beyond 32 MiB: " + name);
                    }

                    output.Write(buffer, 0, read);
                }

                if (total != entry.Length)
                {
                    throw new WidgetPackageException("corrupt", "package entry length mismatch: " + name);
                }

                return output.ToArray();
            }
        }

        private static byte[] RequireFile(Dictionary<string, byte[]> files, string name)
        {
            byte[] value;
            if (!files.TryGetValue(name, out value))
            {
                throw new WidgetPackageException("missing-entry", "package is missing required entry: " + name);
            }

            return value;
        }

        private static string DecodeUtf8(byte[] bytes, string name)
        {
            try
            {
                string text = new UTF8Encoding(false, true).GetString(bytes);
                if (text.Length > 0 && text[0] == '\uFEFF')
                {
                    text = text.Substring(1);
                }

                return text;
            }
            catch (DecoderFallbackException ex)
            {
                throw new WidgetPackageException("encoding", name + " must be valid UTF-8", ex);
            }
        }

        private static string DetectKind(string manifestText)
        {
            try
            {
                JNode node = JNode.Parse(manifestText);
                return node != null && node.Type == JNodeType.Object && node["kind"] != null
                    && node["kind"].Type == JNodeType.String ? node["kind"].AsString() : null;
            }
            catch (Exception ex)
            {
                throw new WidgetPackageException("manifest", "manifest.json is not valid JSON", ex);
            }
        }

        private static void VerifyHashes(byte[] hashesBytes, Dictionary<string, byte[]> files)
        {
            JNode root;
            try
            {
                root = ManifestJson.Object(ManifestJson.Parse(DecodeUtf8(hashesBytes, "hashes.json")), "hashes");
                ManifestJson.Fields(root, "hashes", new[] { "schema", "files" }, new string[0]);
                if (ManifestJson.Integer(root["schema"], "hashes.schema") != 1)
                {
                    throw new PluginManifestException("unsupported hashes schema");
                }

                JNode map = ManifestJson.Object(root["files"], "hashes.files");
                var actualNames = new HashSet<string>(files.Keys.Where(name => name != "hashes.json" && name != "signature.json"), StringComparer.Ordinal);
                if (map.Count != actualNames.Count)
                {
                    throw new PluginManifestException("hashes.files does not cover the package contents");
                }

                foreach (var pair in map.Properties())
                {
                    string name = ValidateEntryName(pair.Key);
                    if (name == "hashes.json" || name == "signature.json" || !actualNames.Contains(name))
                    {
                        throw new PluginManifestException("hashes.files lists an unexpected entry: " + name);
                    }

                    string expected = ManifestValidation.Hash(ManifestJson.String(pair.Value, "hashes.files." + name, 64), "hashes.files." + name);
                    if (!string.Equals(Sha256Hex(files[name]), expected, StringComparison.Ordinal))
                    {
                        throw new WidgetPackageException("hash", "content hash mismatch for package entry: " + name);
                    }
                }
            }
            catch (PluginManifestException ex)
            {
                throw new WidgetPackageException("hashes", ex.Message, ex);
            }
        }

        internal static void RejectExecutable(string name, byte[] bytes)
        {
            string extension = Path.GetExtension(name);
            if (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".so", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".dylib", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".com", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".ps1", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".sh", StringComparison.OrdinalIgnoreCase)
                || (bytes.Length >= 2 && bytes[0] == 'M' && bytes[1] == 'Z')
                || (bytes.Length >= 4 && bytes[0] == 0x7F && bytes[1] == 'E' && bytes[2] == 'L' && bytes[3] == 'F'))
            {
                throw new WidgetPackageException("l0-code", "L0 packages cannot contain executables or scripts: " + name);
            }
        }

        private static string VerifySignature(byte[] signatureBytes, string id, string version, byte[] hashesBytes, RSA trustedKey)
        {
            JNode node;
            try
            {
                node = ManifestJson.Object(ManifestJson.Parse(DecodeUtf8(signatureBytes, "signature.json")), "signature");
                ManifestJson.Fields(node, "signature", new[] { "schema", "algorithm", "keyId", "value" }, new string[0]);
                if (ManifestJson.Integer(node["schema"], "signature.schema") != 1
                    || ManifestJson.String(node["algorithm"], "signature.algorithm", 16) != "rsa-sha256")
                {
                    throw new PluginManifestException("unsupported package signature");
                }

                string keyId = ManifestValidation.KeyName(ManifestJson.String(node["keyId"], "signature.keyId", 128), "signature.keyId");
                string value = ManifestJson.String(node["value"], "signature.value", 8192);
                if (trustedKey == null)
                {
                    return keyId;
                }

                bool valid = trustedKey.VerifyData(SigningPayload(id, version, hashesBytes),
                    Convert.FromBase64String(value), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                if (!valid)
                {
                    throw new WidgetPackageException("signature", "package signature is invalid");
                }

                return keyId;
            }
            catch (PluginManifestException ex)
            {
                throw new WidgetPackageException("signature", ex.Message, ex);
            }
            catch (FormatException ex)
            {
                throw new WidgetPackageException("signature", "package signature is not valid base64", ex);
            }
            catch (CryptographicException ex)
            {
                throw new WidgetPackageException("signature", "package signature verification failed", ex);
            }
        }
    }
}
