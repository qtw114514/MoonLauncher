using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Release
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0 || args[0] == "help" || args[0] == "--help")
                {
                    PrintUsage();
                    return args.Length == 0 ? 2 : 0;
                }

                switch (args[0])
                {
                    case "keygen": return Keygen(ParseOptions(args.Skip(1)));
                    case "publish": return Publish(ParseOptions(args.Skip(1)));
                    case "verify": return Verify(ParseOptions(args.Skip(1)));
                    case "trust": return Trust(ParseOptions(args.Skip(1)));
                    case "--add-key": return AddKey(args[1], ParseOptions(args.Skip(2)));
                    case "--revoke": return Revoke(args[1], ParseOptions(args.Skip(2)));
                    default:
                        Console.Error.WriteLine("Unknown command: " + args[0]);
                        PrintUsage();
                        return 2;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error: " + ex.Message);
                return 1;
            }
        }

        private static int Keygen(Options options)
        {
            string privatePath = Required(options, "private");
            string publicPath = Required(options, "public");
            int bits = options.Single("bits") == null ? 3072 : int.Parse(options.Single("bits"), CultureInfo.InvariantCulture);
            if (bits < 2048 || bits % 1024 != 0) throw new ArgumentException("RSA key size must be a multiple of 1024 and at least 2048");
            EnsureAbsent(privatePath);
            EnsureAbsent(publicPath);
            string publicKey;
            string privateKey = FeedSignature.CreateKeyPair(bits, out publicKey);
            WriteNew(privatePath, privateKey, true);
            WriteNew(publicPath, publicKey);
            Console.WriteLine("Public key fingerprint: " + FeedSignature.Fingerprint(publicKey));
            return 0;
        }

        private static int Publish(Options options)
        {
            string privateKey = File.ReadAllText(Required(options, "key"));
            var privateKeys = new List<string> { privateKey };
            privateKeys.AddRange(options.All("add-key").Select(File.ReadAllText));
            string notes = File.ReadAllText(Required(options, "notes"));
            var feed = new UpdateFeed
            {
                Channel = Required(options, "channel"),
                Revision = long.Parse(Required(options, "revision"), CultureInfo.InvariantCulture),
                Notes = notes,
                Updated = DateTime.UtcNow,
                MinSupported = options.Single("min-supported"),
            };
            string updated = options.Single("updated");
            if (updated != null)
            {
                feed.Updated = DateTime.Parse(updated, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
            }

            string config = options.Single("config");
            if (config != null) feed.Config = JNode.Parse(File.ReadAllText(config));
            var artifactOptions = options.All("artifact").ToList();
            if (artifactOptions.Count == 0) throw new ArgumentException("At least one --artifact is required");
            var artifactFiles = new Dictionary<UpdateArtifact, string>();
            foreach (string value in artifactOptions)
            {
                UpdateArtifact artifact = ReadArtifact(value, out string path);
                feed.Artifacts.Add(artifact);
                artifactFiles.Add(artifact, path);
            }
            VerifyArtifactFiles(artifactFiles);
            ValidatePlatformCompleteness(feed);

            string output = Path.GetFullPath(Required(options, "output"));
            ValidateAgainstExistingFeed(output, feed);

            string envelope = FeedCodec.CreateSignedEnvelope(feed, privateKeys);
            var publicKeys = privateKeys.Select(key => FeedSignature.PublicKeyFromPrivate(key))
                .Select(key => new UpdatePublicKey(FeedSignature.Fingerprint(key), key)).ToList();
            FeedCodec.DecodeAndVerify(envelope, publicKeys);
            VerifyArtifactFiles(artifactFiles);

            string directory = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, envelope);
                FeedCodec.DecodeAndVerify(File.ReadAllText(temp), publicKeys);
                if (File.Exists(output)) File.Replace(temp, output, null);
                else File.Move(temp, output);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }

            Console.WriteLine("Published and verified " + output);
            Console.WriteLine("Revision: " + feed.Revision);
            return 0;
        }

        private static readonly string[] RequiredAvaloniaPlatforms =
        {
            "windows\0x64\0avalonia",
            "macos\0arm64\0avalonia",
            "macos\0x64\0avalonia",
            "linux\0x64\0avalonia",
        };

        private static void ValidatePlatformCompleteness(UpdateFeed feed)
        {
            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (UpdateArtifact artifact in feed.Artifacts)
            {
                if (!FeedCodec.IsValidPackageForPlatform(artifact.Os, artifact.Ui, artifact.Package))
                {
                    throw new InvalidDataException("Invalid package '" + artifact.Package + "' for " + artifact.Os + "/" + artifact.Ui);
                }

                present.Add(artifact.Os + "\0" + artifact.Arch + "\0" + artifact.Ui);
            }

            foreach (string required in RequiredAvaloniaPlatforms)
            {
                if (!present.Contains(required))
                {
                    throw new InvalidDataException("Missing required platform artifact: " + required.Replace('\0', '-'));
                }
            }
        }

        private static void ValidateAgainstExistingFeed(string outputPath, UpdateFeed nextFeed)
        {
            if (!File.Exists(outputPath))
            {
                return;
            }

            UpdateFeed existing = FeedCodec.DecodePayloadUnverified(File.ReadAllText(outputPath));
            if (nextFeed.Revision <= existing.Revision)
            {
                throw new InvalidOperationException(
                    "Revision " + nextFeed.Revision + " must be greater than existing feed revision " + existing.Revision);
            }

            var previousVersions = new Dictionary<string, SemanticVersion>(StringComparer.Ordinal);
            foreach (UpdateArtifact oldArtifact in existing.Artifacts)
            {
                string key = oldArtifact.Os + "\0" + oldArtifact.Arch + "\0" + oldArtifact.Ui;
                previousVersions[key] = SemanticVersion.Parse(oldArtifact.Version);
            }

            foreach (UpdateArtifact newArtifact in nextFeed.Artifacts)
            {
                string key = newArtifact.Os + "\0" + newArtifact.Arch + "\0" + newArtifact.Ui;
                if (previousVersions.TryGetValue(key, out SemanticVersion oldVersion)
                    && SemanticVersion.Parse(newArtifact.Version).CompareTo(oldVersion) < 0)
                {
                    throw new InvalidOperationException(
                        "Version downgrade rejected for " + key.Replace('\0', '-') + ": " + newArtifact.Version + " < " + oldVersion);
                }
            }
        }

        private static int Verify(Options options)
        {
            string envelope = File.ReadAllText(Required(options, "feed"));
            var keys = ReadTrustedKeys(options).ToList();
            if (keys.Count == 0) throw new ArgumentException("Use --public or --store with at least one trusted key");
            UpdateFeed feed = FeedCodec.DecodeAndVerify(envelope, keys);
            Console.WriteLine("Signature valid");
            Console.WriteLine("Channel: " + feed.Channel);
            Console.WriteLine("Revision: " + feed.Revision);
            Console.WriteLine("Artifacts: " + feed.Artifacts.Count);
            return 0;
        }

        private static int Trust(Options options)
        {
            string add = options.Single("add-key");
            if (add != null) return AddKey(add, options);
            string revoke = options.Single("revoke");
            if (revoke != null) return Revoke(revoke, options);
            throw new ArgumentException("Use trust --add-key <public-key.xml> or trust --revoke <fingerprint>");
        }

        private static int AddKey(string publicPath, Options options)
        {
            var store = new TrustedKeyStore(Required(options, "store"));
            string fingerprint = store.Trust(File.ReadAllText(publicPath), Required(options, "fingerprint"));
            Console.WriteLine("Trusted " + fingerprint);
            return 0;
        }

        private static int Revoke(string fingerprint, Options options)
        {
            var store = new TrustedKeyStore(Required(options, "store"));
            if (!store.Revoke(fingerprint)) throw new ArgumentException("Fingerprint is not trusted");
            Console.WriteLine("Revoked " + fingerprint);
            return 0;
        }

        private static IEnumerable<UpdatePublicKey> ReadTrustedKeys(Options options)
        {
            foreach (string path in options.All("public"))
            {
                string key = File.ReadAllText(path);
                yield return new UpdatePublicKey(FeedSignature.Fingerprint(key), key);
            }

            string store = options.Single("store");
            if (store != null)
            {
                foreach (UpdatePublicKey key in new TrustedKeyStore(store).GetTrustedKeys()) yield return key;
            }
        }

        private static UpdateArtifact ReadArtifact(string value, out string path)
        {
            string[] parts = value.Split(',');
            if (parts.Length != 7) throw new ArgumentException("Artifact format: os,arch,ui,version,package,path,url[|mirror]");
            path = Path.GetFullPath(parts[5]);
            if (!File.Exists(path)) throw new FileNotFoundException("Artifact not found", path);
            var artifact = new UpdateArtifact
            {
                Os = parts[0],
                Arch = parts[1],
                Ui = parts[2],
                Version = parts[3],
                Package = parts[4],
                Size = new FileInfo(path).Length,
                Sha256 = HashFile(path),
            };
            artifact.Urls = parts[6].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            return artifact;
        }

        private static void VerifyArtifactFiles(Dictionary<UpdateArtifact, string> artifactFiles)
        {
            foreach (var pair in artifactFiles)
            {
                UpdateDownloader.VerifyFile(pair.Value, pair.Key.Size, pair.Key.Sha256);
            }
        }

        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create()) return FeedSignature.Hex(sha.ComputeHash(stream));
        }

        private static Options ParseOptions(IEnumerable<string> args)
        {
            var options = new Options();
            string[] values = args.ToArray();
            for (int i = 0; i < values.Length; i++)
            {
                string name = values[i];
                if (!name.StartsWith("--", StringComparison.Ordinal) || i + 1 >= values.Length)
                    throw new ArgumentException("Expected --option <value>, got " + name);
                options.Add(name.Substring(2), values[++i]);
            }

            return options;
        }

        private static string Required(Options options, string name)
        {
            return options.Single(name) ?? throw new ArgumentException("Missing --" + name);
        }

        private static void EnsureAbsent(string path)
        {
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("Refusing to overwrite " + path);
        }

        private static void WriteNew(string path, string contents, bool restrictToOwner = false)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
                if (!PlatformInfo.IsWindows)
                {
                    PlatformInfo.RestrictToCurrentUser(directory);
                }
            }

            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (restrictToOwner && !PlatformInfo.IsWindows)
                {
                    PlatformInfo.RestrictToCurrentUser(path);
                }

                using (var writer = new StreamWriter(stream)) writer.Write(contents);
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("MoonLauncher schema 2 release tool");
            Console.WriteLine("keygen --private private.xml --public public.xml [--bits 3072]");
            Console.WriteLine("publish --key private.xml --output feed.json --channel stable --revision 1 --notes notes.md");
            Console.WriteLine("  --artifact os,arch,ui,version,package,path,url[|mirror] [--config config.json] [--add-key other-private.xml]");
            Console.WriteLine("verify --feed feed.json (--public public.xml | --store trusted-keys.json)");
            Console.WriteLine("trust --add-key public.xml --store trusted-keys.json --fingerprint <sha256>");
            Console.WriteLine("trust --revoke <fingerprint> --store trusted-keys.json");
        }

        private sealed class Options
        {
            private readonly Dictionary<string, List<string>> _values = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            public void Add(string name, string value)
            {
                if (!_values.TryGetValue(name, out List<string> values)) _values[name] = values = new List<string>();
                values.Add(value);
            }

            public string Single(string name)
            {
                List<string> values = All(name);
                if (values.Count > 1) throw new ArgumentException("--" + name + " can only be specified once");
                return values.Count == 0 ? null : values[0];
            }

            public List<string> All(string name)
            {
                return _values.TryGetValue(name, out List<string> values) ? values : new List<string>();
            }
        }
    }
}
