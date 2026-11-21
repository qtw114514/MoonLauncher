using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.L1
{
    public sealed class L1TrustPolicy
    {
        private readonly Dictionary<string, RSA> _trustedKeys = new Dictionary<string, RSA>(StringComparer.Ordinal);
        private readonly HashSet<string> _unsignedConfirmations = new HashSet<string>(StringComparer.Ordinal);

        public void AddTrustedKey(string keyId, RSA publicKey)
        {
            if (keyId == null || publicKey == null)
            {
                throw new ArgumentNullException(keyId == null ? "keyId" : "publicKey");
            }

            _trustedKeys[keyId] = publicKey;
        }

        public void ConfirmUnsignedRisk(L1PluginManifest manifest)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException("manifest");
            }

            if (manifest.Signature != null)
            {
                throw new ArgumentException("signed plugins do not use unsigned risk confirmation", "manifest");
            }

            _unsignedConfirmations.Add(Identity(manifest));
        }

        public void Authorize(L1PluginManifest manifest, string assemblyPath, bool unsignedPluginsEnabled)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException("manifest");
            }

            string actualHash = ComputeHash(assemblyPath);
            if (!string.Equals(actualHash, manifest.Sha256, StringComparison.Ordinal))
            {
                throw new PluginTrustException("plugin assembly hash does not match its manifest");
            }

            if (manifest.Signature == null)
            {
                if (!unsignedPluginsEnabled || !_unsignedConfirmations.Contains(Identity(manifest)))
                {
                    throw new PluginTrustException("unsigned plugin requires explicit enablement and risk confirmation");
                }

                return;
            }

            RSA key;
            if (!_trustedKeys.TryGetValue(manifest.Signature.KeyId, out key))
            {
                throw new PluginTrustException("plugin signing key is not trusted");
            }

            bool valid;
            try
            {
                valid = key.VerifyData(manifest.SignaturePayload(), Convert.FromBase64String(manifest.Signature.Value),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            catch (CryptographicException ex)
            {
                throw new PluginTrustException("plugin signature could not be verified: " + ex.Message);
            }

            if (!valid)
            {
                throw new PluginTrustException("plugin signature is invalid");
            }
        }

        private static string Identity(L1PluginManifest manifest)
        {
            return manifest.Id + "\n" + manifest.Version + "\n" + manifest.Sha256;
        }

        private static string ComputeHash(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException("path");
            }

            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
            {
                return string.Concat(Array.ConvertAll(sha.ComputeHash(stream), value => value.ToString("x2")));
            }
        }
    }
}
