using System;
using System.IO;
using System.Text;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class ScaffoldingManifestProtocolTests : IDisposable
    {
        private const string MachineId = "0123456789abcdef0123456789abcdef";
        private const string UserId = "fedcba9876543210fedcba9876543210";

        private readonly string _dir;

        public ScaffoldingManifestProtocolTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-scaffolding-manifest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [Fact]
        public void ValidManifestRoundTripsAndProtocolNegotiationMatchesExactToken()
        {
            byte[] raw = Encoding.UTF8.GetBytes("[{\"name\":\"Sodium\",\"version\":\"0.6.0\"}]");
            var payload = new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = raw };

            byte[] request = ScaffoldingManifestProtocol.BuildRequest(payload, MachineId, UserId);
            ManifestParseResult parsed = ScaffoldingManifestProtocol.ParseRequest(request);

            Assert.True(parsed.IsSuccess);
            Assert.Equal(1, parsed.Manifest.ProtocolVersion);
            Assert.Equal(MachineId, parsed.Manifest.MachineId);
            Assert.Equal(UserId, parsed.Manifest.UserId);
            Assert.Equal("mod-list.json", parsed.Manifest.FileName);
            Assert.Equal(ScaffoldingManifestProtocol.ComputeSha256Hex(raw), parsed.Manifest.Sha256);
            Assert.Equal(raw, parsed.Manifest.RawBytes);

            Assert.True(ScaffoldingManifestProtocol.ProtocolsContainClientManifest(
                Encoding.ASCII.GetBytes("c:ping\0moonlauncher:client_manifest\0c:server_port")));
            Assert.False(ScaffoldingManifestProtocol.ProtocolsContainClientManifest(
                Encoding.ASCII.GetBytes("xmoonlauncher:client_manifest\0moonlauncher:client_manifest_extra")));
            Assert.False(ScaffoldingManifestProtocol.ProtocolsContainClientManifest(
                Encoding.ASCII.GetBytes("c:ping\0c:protocols\0c:server_port")));
        }

        [Fact]
        public void RejectsNonUtf8InvalidJsonEmptyNonArrayAndOversizedPayloads()
        {
            Assert.NotNull(ScaffoldingManifestProtocol.ValidateManifestBytes(new byte[0]));
            Assert.NotNull(ScaffoldingManifestProtocol.ValidateManifestBytes(new byte[] { 0xFF, 0xFE }));
            Assert.NotNull(ScaffoldingManifestProtocol.ValidateManifestBytes(Encoding.UTF8.GetBytes("not json")));
            Assert.NotNull(ScaffoldingManifestProtocol.ValidateManifestBytes(Encoding.UTF8.GetBytes("{\"a\":1}")));

            var oversized = new ScaffoldingModListPayload
            {
                FileName = "mod-list.json",
                RawBytes = new byte[ScaffoldingManifestProtocol.MaxManifestBytes + 1],
            };
            Assert.Throws<InvalidDataException>(() => ScaffoldingManifestProtocol.BuildRequest(oversized, MachineId, UserId));
        }

        [Fact]
        public void ParseRejectsShaMismatchAndEntryOrStringLimits()
        {
            byte[] raw = Encoding.UTF8.GetBytes("[]");
            JNode badHashMeta = CreateMetadata("mod-list.json", new string('0', 64));
            ManifestParseResult hashResult = ScaffoldingManifestProtocol.ParseRequest(EncodeRawRequest(badHashMeta, raw));
            Assert.False(hashResult.IsSuccess);
            Assert.Equal(ScaffoldingManifestProtocol.StatusHashMismatch, hashResult.ErrorStatus);

            JNode tooMany = JNode.CreateArray();
            for (int i = 0; i <= ScaffoldingManifestProtocol.MaxModEntries; i++)
            {
                tooMany.Add(JNode.CreateNull());
            }

            byte[] tooManyBytes = Encoding.UTF8.GetBytes(tooMany.Serialize());
            ManifestParseResult countResult = ScaffoldingManifestProtocol.ParseRequest(
                EncodeRawRequest(CreateMetadata("mod-list.json", ScaffoldingManifestProtocol.ComputeSha256Hex(tooManyBytes)), tooManyBytes));
            Assert.False(countResult.IsSuccess);
            Assert.Equal(ScaffoldingManifestProtocol.StatusInvalidManifest, countResult.ErrorStatus);

            JNode longString = JNode.CreateArray();
            JNode obj = JNode.CreateObject();
            obj["value"] = JNode.CreateString(new string('a', ScaffoldingManifestProtocol.MaxJsonStringChars + 1));
            longString.Add(obj);
            byte[] longBytes = Encoding.UTF8.GetBytes(longString.Serialize());
            ManifestParseResult stringResult = ScaffoldingManifestProtocol.ParseRequest(
                EncodeRawRequest(CreateMetadata("mod-list.json", ScaffoldingManifestProtocol.ComputeSha256Hex(longBytes)), longBytes));
            Assert.False(stringResult.IsSuccess);
            Assert.Equal(ScaffoldingManifestProtocol.StatusInvalidManifest, stringResult.ErrorStatus);
        }

        [Fact]
        public void MaliciousFileNameCannotEscapeSaveDirectory()
        {
            byte[] raw = Encoding.UTF8.GetBytes("[{\"name\":\"Example\"}]");
            byte[] request = EncodeRawRequest(
                CreateMetadata("../../outside.json", ScaffoldingManifestProtocol.ComputeSha256Hex(raw)),
                raw);
            ManifestParseResult parsed = ScaffoldingManifestProtocol.ParseRequest(request);
            Assert.True(parsed.IsSuccess);

            string saveDir = Path.Combine(_dir, "received");
            ScaffoldingManifestRecord saved = ScaffoldingManifestProtocol.SaveManifest(parsed.Manifest, saveDir);

            Assert.Equal(Path.GetFileName(saved.SavedFile), saved.SavedFile);
            Assert.Equal(raw, File.ReadAllBytes(Path.Combine(saveDir, saved.SavedFile)));
            Assert.False(File.Exists(Path.Combine(_dir, "outside.json")));
            Assert.Equal(2, Directory.GetFiles(saveDir).Length);
        }

        [Fact]
        public void ModListExporterScansModsAndProducesValidManifestPayload()
        {
            string gameDir = Path.Combine(_dir, ".minecraft");
            var repo = new GameRepo(gameDir);
            var version = new InstalledVersion { Id = "1.21.1-fabric", Loader = VersionLoader.Fabric };
            string modsDir = ContentDirs.GetModsDir(repo, version.Id, version.Loader, ContentDirs.DefaultIsolation);
            Directory.CreateDirectory(modsDir);
            File.WriteAllBytes(Path.Combine(modsDir, "sodium.jar"), new byte[] { 1, 2, 3, 4 });
            File.WriteAllBytes(Path.Combine(modsDir, "iris.jar.disabled"), new byte[] { 5, 6 });

            var exporter = new ScaffoldingModListExporter();
            ScaffoldingModListPayload payload = exporter.Export(repo, version, ContentDirs.DefaultIsolation);

            Assert.Equal(ScaffoldingModListExporter.DefaultFileName, payload.FileName);
            Assert.Null(ScaffoldingManifestProtocol.ValidateManifestBytes(payload.RawBytes));
            JNode array = JNode.Parse(Encoding.UTF8.GetString(payload.RawBytes));
            Assert.Equal(2, array.Count);
        }

        private static JNode CreateMetadata(string fileName, string sha256)
        {
            JNode meta = JNode.CreateObject();
            meta["protocol_version"] = JNode.CreateNumber(1);
            meta["machine_id"] = JNode.CreateString(MachineId);
            meta["user_id"] = JNode.CreateString(UserId);
            meta["file_name"] = JNode.CreateString(fileName);
            meta["sha256"] = JNode.CreateString(sha256);
            return meta;
        }

        private static byte[] EncodeRawRequest(JNode metadata, byte[] raw)
        {
            byte[] metaBytes = Encoding.UTF8.GetBytes(metadata.Serialize());
            var request = new byte[4 + metaBytes.Length + raw.Length];
            ScaffoldingFrameCodec.WriteUInt32BigEndian(request, 0, (uint)metaBytes.Length);
            Buffer.BlockCopy(metaBytes, 0, request, 4, metaBytes.Length);
            Buffer.BlockCopy(raw, 0, request, 4 + metaBytes.Length, raw.Length);
            return request;
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }
    }
}
