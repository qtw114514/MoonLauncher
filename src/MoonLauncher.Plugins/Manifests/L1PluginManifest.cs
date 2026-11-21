using System.Text;

namespace MoonLauncher.Plugins.Manifests
{
    public sealed class L1PluginManifest
    {
        internal L1PluginManifest(string id, string version, string entry, string sha256, L1PluginSignature signature)
        {
            Id = id;
            Version = version;
            Entry = entry;
            Sha256 = sha256;
            Signature = signature;
        }

        public string Id { get; private set; }

        public string Version { get; private set; }

        public string Entry { get; private set; }

        public string Sha256 { get; private set; }

        public L1PluginSignature Signature { get; private set; }

        public byte[] SignaturePayload()
        {
            return Encoding.UTF8.GetBytes("MoonLauncher-L1-v1\n" + Id + "\n" + Version + "\n" + Sha256 + "\n");
        }
    }

    public sealed class L1PluginSignature
    {
        internal L1PluginSignature(string keyId, string value)
        {
            KeyId = keyId;
            Value = value;
        }

        public string KeyId { get; private set; }

        public string Value { get; private set; }
    }
}
