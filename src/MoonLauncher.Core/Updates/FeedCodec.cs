using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Updates
{
    public sealed class UpdatePublicKey
    {
        public UpdatePublicKey(string fingerprint, string publicKeyXml)
        {
            Fingerprint = fingerprint;
            PublicKeyXml = publicKeyXml;
        }

        public string Fingerprint { get; private set; }
        public string PublicKeyXml { get; private set; }
    }

    public static class FeedCodec
    {
        public const int Schema = 2;

        public static byte[] CreatePayload(UpdateFeed feed)
        {
            ValidateFeed(feed);
            var root = JNode.CreateObject();
            root["channel"] = JNode.CreateString(feed.Channel);
            root["revision"] = JNode.CreateNumber(feed.Revision);
            root["updated"] = JNode.CreateString(feed.Updated.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture));
            root["notes"] = JNode.CreateString(feed.Notes);
            if (!string.IsNullOrEmpty(feed.MinSupported))
            {
                root["minSupported"] = JNode.CreateString(feed.MinSupported);
            }

            if (feed.Config != null)
            {
                root["config"] = feed.Config;
            }

            var artifacts = JNode.CreateArray();
            for (int i = 0; i < feed.Artifacts.Count; i++)
            {
                UpdateArtifact artifact = feed.Artifacts[i];
                var node = JNode.CreateObject();
                node["os"] = JNode.CreateString(artifact.Os);
                node["arch"] = JNode.CreateString(artifact.Arch);
                node["ui"] = JNode.CreateString(artifact.Ui);
                node["version"] = JNode.CreateString(artifact.Version);
                node["package"] = JNode.CreateString(artifact.Package);
                node["size"] = JNode.CreateNumber(artifact.Size);
                node["sha256"] = JNode.CreateString(artifact.Sha256);
                var urls = JNode.CreateArray();
                for (int u = 0; u < artifact.Urls.Count; u++)
                {
                    urls.Add(JNode.CreateString(artifact.Urls[u]));
                }

                node["urls"] = urls;
                artifacts.Add(node);
            }

            root["artifacts"] = artifacts;
            return Encoding.UTF8.GetBytes(root.Serialize());
        }

        public static string CreateSignedEnvelope(UpdateFeed feed, IEnumerable<string> privateKeys)
        {
            byte[] payload = CreatePayload(feed);
            var envelope = JNode.CreateObject();
            envelope["schema"] = JNode.CreateNumber(Schema);
            envelope["payload"] = JNode.CreateString(Convert.ToBase64String(payload));
            var signatures = JNode.CreateArray();
            foreach (string privateKey in privateKeys)
            {
                string publicKey = FeedSignature.PublicKeyFromPrivate(privateKey);
                var signature = JNode.CreateObject();
                signature["key"] = JNode.CreateString(FeedSignature.Fingerprint(publicKey));
                signature["algo"] = JNode.CreateString(FeedSignature.Algorithm);
                signature["sig"] = JNode.CreateString(FeedSignature.Sign(payload, privateKey));
                signatures.Add(signature);
            }

            envelope["signatures"] = signatures;
            return envelope.Serialize();
        }

        public static UpdateFeed DecodeAndVerify(string envelopeText, IEnumerable<UpdatePublicKey> trustedKeys)
        {
            JNode envelope;
            try
            {
                envelope = JNode.Parse(envelopeText);
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException(L.Updates.InvalidFeed, ex);
            }

            Require(envelope != null && envelope.Type == JNodeType.Object);
            Require(Number(envelope["schema"], "schema") == Schema);
            byte[] payload;
            try
            {
                payload = Convert.FromBase64String(String(envelope["payload"], "payload"));
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException(L.Updates.InvalidFeed, ex);
            }

            JNode signatures = envelope["signatures"];
            Require(signatures != null && signatures.Type == JNodeType.Array && signatures.Count > 0);
            bool verified = false;
            var keys = new Dictionary<string, UpdatePublicKey>(StringComparer.OrdinalIgnoreCase);
            if (trustedKeys != null)
            {
                foreach (UpdatePublicKey key in trustedKeys)
                {
                    if (key != null)
                    {
                        keys[key.Fingerprint] = key;
                    }
                }
            }

            for (int i = 0; i < signatures.Count && !verified; i++)
            {
                JNode signature = signatures.Get(i);
                Require(signature != null && signature.Type == JNodeType.Object);
                string fingerprint = String(signature["key"], "signatures.key");
                Require(String(signature["algo"], "signatures.algo") == FeedSignature.Algorithm);
                UpdatePublicKey key;
                if (keys.TryGetValue(fingerprint, out key)
                    && FeedSignature.Verify(payload, String(signature["sig"], "signatures.sig"), key.PublicKeyXml))
                {
                    verified = true;
                }
            }

            if (!verified)
            {
                throw new InvalidDataException(L.Updates.SignatureNotTrusted);
            }

            return ParsePayload(payload);
        }

        public static UpdateFeed ParsePayload(byte[] payload)
        {
            JNode root;
            try
            {
                root = JNode.Parse(Encoding.UTF8.GetString(payload));
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException(L.Updates.InvalidFeed, ex);
            }

            Require(root != null && root.Type == JNodeType.Object);
            var feed = new UpdateFeed
            {
                Channel = String(root["channel"], "channel"),
                Revision = Integer(root["revision"], "revision"),
                Notes = String(root["notes"], "notes"),
            };
            string updated = String(root["updated"], "updated");
            DateTime parsed;
            var formats = new[] { "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'" };
            if (!DateTime.TryParseExact(updated, formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
            {
                throw new InvalidDataException(L.Updates.InvalidFeed);
            }

            feed.Updated = parsed;
            if (root["minSupported"] != null)
            {
                feed.MinSupported = String(root["minSupported"], "minSupported");
            }

            feed.Config = root["config"];
            JNode artifacts = root["artifacts"];
            Require(artifacts != null && artifacts.Type == JNodeType.Array && artifacts.Count > 0);
            var identities = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < artifacts.Count; i++)
            {
                JNode node = artifacts.Get(i);
                Require(node != null && node.Type == JNodeType.Object);
                var artifact = new UpdateArtifact
                {
                    Os = String(node["os"], "artifacts.os"),
                    Arch = String(node["arch"], "artifacts.arch"),
                    Ui = String(node["ui"], "artifacts.ui"),
                    Version = String(node["version"], "artifacts.version"),
                    Package = String(node["package"], "artifacts.package"),
                    Size = Integer(node["size"], "artifacts.size"),
                    Sha256 = String(node["sha256"], "artifacts.sha256"),
                };
                JNode urls = node["urls"];
                Require(urls != null && urls.Type == JNodeType.Array && urls.Count > 0);
                for (int u = 0; u < urls.Count; u++)
                {
                    artifact.Urls.Add(String(urls.Get(u), "artifacts.urls"));
                }

                Require(identities.Add(artifact.Os + "\0" + artifact.Arch + "\0" + artifact.Ui));
                feed.Artifacts.Add(artifact);
            }

            ValidateFeed(feed);
            return feed;
        }

        public static UpdateFeed DecodePayloadUnverified(string envelopeJson)
        {
            JNode envelope;
            try
            {
                envelope = JNode.Parse(envelopeJson);
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException(L.Updates.InvalidFeed, ex);
            }

            Require(envelope != null && envelope.Type == JNodeType.Object);
            Require(Number(envelope["schema"], "schema") == Schema);
            byte[] payloadBytes;
            try
            {
                payloadBytes = Convert.FromBase64String(String(envelope["payload"], "payload"));
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException(L.Updates.InvalidFeed, ex);
            }

            return ParsePayload(payloadBytes);
        }

        public static void ValidateFeed(UpdateFeed feed)
        {
            Require(feed != null);
            Require(feed.Channel == "stable" || feed.Channel == "beta");
            Require(feed.Revision > 0 && feed.Revision <= 9007199254740991L);
            Require(feed.Notes != null);
            if (!string.IsNullOrEmpty(feed.MinSupported)) SemanticVersion.Parse(feed.MinSupported);
            Require(feed.Artifacts != null && feed.Artifacts.Count > 0);
            var identities = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < feed.Artifacts.Count; i++)
            {
                UpdateArtifact artifact = feed.Artifacts[i];
                Require(artifact != null);
                Require(artifact.Os == "windows" || artifact.Os == "macos" || artifact.Os == "linux");
                Require(artifact.Arch == "x64" || artifact.Arch == "arm64");
                Require(artifact.Ui == "wpf" || artifact.Ui == "avalonia");
                Require(!(artifact.Ui == "wpf" && artifact.Os != "windows"));
                SemanticVersion.Parse(artifact.Version);
                Require(IsValidPackageForPlatform(artifact.Os, artifact.Ui, artifact.Package));
                Require(artifact.Size > 0 && artifact.Size <= 9007199254740991L);
                Require(IsSha256(artifact.Sha256));
                Require(artifact.Urls != null && artifact.Urls.Count > 0);
                for (int u = 0; u < artifact.Urls.Count; u++)
                {
                    Uri uri;
                    Require(Uri.TryCreate(artifact.Urls[u], UriKind.Absolute, out uri));
                    Require(uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
                }

                Require(identities.Add(artifact.Os + "\0" + artifact.Arch + "\0" + artifact.Ui));
            }
        }

        public static bool IsValidPackageForPlatform(string os, string ui, string package)
        {
            if (os == "windows")
            {
                return (ui == "wpf" || ui == "avalonia") && (package == "exe" || package == "zip");
            }

            if (os == "macos")
            {
                return ui == "avalonia" && package == "zip";
            }

            if (os == "linux")
            {
                return ui == "avalonia" && package == "tar.gz";
            }

            return false;
        }

        private static bool IsSha256(string value)
        {
            if (value == null || value.Length != 64) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }

            return true;
        }

        private static string String(JNode node, string name)
        {
            Require(node != null && node.Type == JNodeType.String && !string.IsNullOrEmpty(node.AsString()));
            return node.AsString();
        }

        private static long Integer(JNode node, string name)
        {
            double value = Number(node, name);
            Require(value >= long.MinValue && value <= long.MaxValue && value == Math.Floor(value));
            return (long)value;
        }

        private static double Number(JNode node, string name)
        {
            Require(node != null && node.Type == JNodeType.Number && !double.IsNaN(node.AsNumber()) && !double.IsInfinity(node.AsNumber()));
            return node.AsNumber();
        }

        private static void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException(L.Updates.InvalidFeed);
        }
    }
}
