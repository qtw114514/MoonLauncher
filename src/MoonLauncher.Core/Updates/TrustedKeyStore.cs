using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Updates
{
    public interface ITrustedKeyStore
    {
        IList<UpdatePublicKey> GetTrustedKeys();
    }

    public sealed class TrustedKeyStore : ITrustedKeyStore
    {
        private readonly string _path;
        private readonly IList<UpdatePublicKey> _builtin;
        private readonly List<UpdatePublicKey> _keys = new List<UpdatePublicKey>();

        public TrustedKeyStore(string path)
            : this(path, null)
        {
        }

        // builtin 钥匙始终可信，不参与文件存取，因此 Revoke 碰不到它们
        public TrustedKeyStore(string path, IList<UpdatePublicKey> builtinKeys)
        {
            _path = Path.GetFullPath(path);
            _builtin = builtinKeys ?? new List<UpdatePublicKey>();
            Load();
        }

        public IList<UpdatePublicKey> GetTrustedKeys()
        {
            lock (_keys)
            {
                var merged = new List<UpdatePublicKey>(_builtin);
                for (int i = 0; i < _keys.Count; i++)
                {
                    if (!ContainsFingerprint(merged, _keys[i].Fingerprint))
                    {
                        merged.Add(_keys[i]);
                    }
                }

                return merged;
            }
        }

        public string Trust(string publicKeyXml, string expectedFingerprint)
        {
            if (string.IsNullOrWhiteSpace(expectedFingerprint))
            {
                throw new ArgumentException(L.Updates.FingerprintRequired, "expectedFingerprint");
            }

            publicKeyXml = FeedSignature.NormalizePublicKey(publicKeyXml);
            string actual = FeedSignature.Fingerprint(publicKeyXml);
            if (!string.Equals(actual, expectedFingerprint.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(L.Updates.FingerprintMismatch);
            }

            lock (_keys)
            {
                for (int i = 0; i < _keys.Count; i++)
                {
                    if (string.Equals(_keys[i].Fingerprint, actual, StringComparison.OrdinalIgnoreCase))
                    {
                        _keys[i] = new UpdatePublicKey(actual, publicKeyXml);
                        Save();
                        return actual;
                    }
                }

                _keys.Add(new UpdatePublicKey(actual, publicKeyXml));
                Save();
                return actual;
            }
        }

        public bool Revoke(string fingerprint)
        {
            bool removed;
            lock (_keys)
            {
                removed = _keys.RemoveAll(key => string.Equals(key.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase)) != 0;
                if (removed) Save();
            }

            return removed;
        }

        private static bool ContainsFingerprint(IList<UpdatePublicKey> keys, string fingerprint)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                if (string.Equals(keys[i].Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void Load()
        {
            if (!File.Exists(_path)) return;
            try
            {
                LoadCore();
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                _keys.Clear();
                Log.Warn("invalid trusted key store ignored: " + ex.Message);
            }
        }

        private void LoadCore()
        {
            var root = JNode.Parse(File.ReadAllText(_path));
            if (root == null || root.Type != JNodeType.Object || root["keys"] == null || root["keys"].Type != JNodeType.Array)
            {
                throw new InvalidDataException(L.Updates.InvalidTrustStore);
            }

            for (int i = 0; i < root["keys"].Count; i++)
            {
                JNode node = root["keys"].Get(i);
                if (node == null || node.Type != JNodeType.Object
                    || node["fingerprint"] == null || node["fingerprint"].Type != JNodeType.String
                    || node["publicKey"] == null || node["publicKey"].Type != JNodeType.String)
                {
                    throw new InvalidDataException(L.Updates.InvalidTrustStore);
                }

                string publicKey = FeedSignature.NormalizePublicKey(node["publicKey"].AsString());
                string fingerprint = FeedSignature.Fingerprint(publicKey);
                if (!string.Equals(fingerprint, node["fingerprint"].AsString(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(L.Updates.InvalidTrustStore);
                }

                _keys.Add(new UpdatePublicKey(fingerprint, publicKey));
            }
        }

        private void Save()
        {
            string directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var root = JNode.CreateObject();
            var keys = JNode.CreateArray();
            for (int i = 0; i < _keys.Count; i++)
            {
                var node = JNode.CreateObject();
                node["fingerprint"] = JNode.CreateString(_keys[i].Fingerprint);
                node["publicKey"] = JNode.CreateString(_keys[i].PublicKeyXml);
                keys.Add(node);
            }

            root["keys"] = keys;
            string temp = _path + ".tmp";
            File.WriteAllText(temp, root.Serialize());
            if (File.Exists(_path))
            {
                File.Replace(temp, _path, null);
            }
            else
            {
                File.Move(temp, _path);
            }
        }
    }
}
