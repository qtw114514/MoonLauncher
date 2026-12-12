using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    internal sealed class ParsedManifestRequest
    {
        public int ProtocolVersion { get; set; }

        public string MachineId { get; set; }

        public string UserId { get; set; }

        public string FileName { get; set; }

        public string Sha256 { get; set; }

        public byte[] RawBytes { get; set; }
    }

    internal sealed class ManifestParseResult
    {
        private ManifestParseResult(ParsedManifestRequest manifest, byte errorStatus, string errorMessage)
        {
            Manifest = manifest;
            ErrorStatus = errorStatus;
            ErrorMessage = errorMessage;
        }

        public bool IsSuccess
        {
            get { return Manifest != null; }
        }

        public ParsedManifestRequest Manifest { get; private set; }

        public byte ErrorStatus { get; private set; }

        public string ErrorMessage { get; private set; }

        public static ManifestParseResult Ok(ParsedManifestRequest manifest)
        {
            return new ManifestParseResult(manifest, 0, null);
        }

        public static ManifestParseResult Fail(byte status, string message)
        {
            return new ManifestParseResult(null, status, message);
        }
    }

    internal static class ScaffoldingManifestProtocol
    {
        public const string Namespace = "moonlauncher";
        public const string PathName = "client_manifest";
        public const string FullName = "moonlauncher:client_manifest";

        public const int ProtocolVersion = 1;
        public const int MaxMetadataBytes = 64 * 1024;
        public const int MaxManifestBytes = 1024 * 1024;
        public const int MaxRequestBytes = 4 + MaxMetadataBytes + MaxManifestBytes;
        public const int MaxModEntries = 4096;
        public const int MaxJsonStringChars = 4096;
        public const int MaxFileNameBytes = 255;
        public const int MaxStoredManifestsPerRoom = 64;

        public const byte StatusInvalidRequest = 32;
        public const byte StatusTooLarge = 33;
        public const byte StatusUnregisteredGuest = 34;
        public const byte StatusInvalidManifest = 35;
        public const byte StatusHashMismatch = 36;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static bool ProtocolsContainClientManifest(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return false;
            }

            byte[] target = Encoding.ASCII.GetBytes(FullName);
            int start = 0;
            for (int i = 0; i <= data.Length; i++)
            {
                if (i == data.Length || data[i] == 0)
                {
                    int len = i - start;
                    if (len == target.Length)
                    {
                        bool match = true;
                        for (int j = 0; j < len; j++)
                        {
                            if (data[start + j] != target[j])
                            {
                                match = false;
                                break;
                            }
                        }

                        if (match)
                        {
                            return true;
                        }
                    }

                    start = i + 1;
                }
            }

            return false;
        }

        public static byte[] BuildRequest(ScaffoldingModListPayload payload, string machineId, string userId)
        {
            if (payload == null)
            {
                throw new ArgumentNullException("payload");
            }

            if (!ScaffoldingIdentityStore.IsLowerHex(machineId, ScaffoldingIdentityStore.IdHexLength))
            {
                throw new ArgumentException("machine_id must be 32 lowercase hex characters.", "machineId");
            }

            if (!ScaffoldingIdentityStore.IsLowerHex(userId, ScaffoldingIdentityStore.IdHexLength))
            {
                throw new ArgumentException("user_id must be 32 lowercase hex characters.", "userId");
            }

            if (!IsValidFileName(payload.FileName))
            {
                throw new ArgumentException("file_name is invalid.", "payload");
            }

            byte[] raw = payload.RawBytes ?? new byte[0];
            if (raw.Length > MaxManifestBytes)
            {
                throw new InvalidDataException("Mod list is larger than 1 MiB.");
            }

            string validationError = ValidateManifestBytes(raw);
            if (validationError != null)
            {
                throw new InvalidDataException(validationError);
            }

            string sha256 = ComputeSha256Hex(raw);
            JNode metadataNode = JNode.CreateObject();
            metadataNode["protocol_version"] = JNode.CreateNumber(ProtocolVersion);
            metadataNode["machine_id"] = JNode.CreateString(machineId);
            metadataNode["user_id"] = JNode.CreateString(userId);
            metadataNode["file_name"] = JNode.CreateString(payload.FileName);
            metadataNode["sha256"] = JNode.CreateString(sha256);

            byte[] metadataBytes = StrictUtf8.GetBytes(metadataNode.Serialize());
            if (metadataBytes.Length > MaxMetadataBytes)
            {
                throw new InvalidDataException("Manifest metadata is larger than 64 KiB.");
            }

            var request = new byte[4 + metadataBytes.Length + raw.Length];
            ScaffoldingFrameCodec.WriteUInt32BigEndian(request, 0, (uint)metadataBytes.Length);
            Buffer.BlockCopy(metadataBytes, 0, request, 4, metadataBytes.Length);
            Buffer.BlockCopy(raw, 0, request, 4 + metadataBytes.Length, raw.Length);
            return request;
        }

        public static ManifestParseResult ParseRequest(byte[] request)
        {
            if (request == null || request.Length < 4)
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest request is missing its metadata length.");
            }

            if (request.Length > MaxRequestBytes)
            {
                return ManifestParseResult.Fail(StatusTooLarge, "Manifest request is too large.");
            }

            uint metadataLength = ScaffoldingFrameCodec.ReadUInt32BigEndian(request, 0);
            if (metadataLength > MaxMetadataBytes)
            {
                return ManifestParseResult.Fail(StatusTooLarge, "Manifest metadata is too large.");
            }

            long metadataEndLong = 4L + metadataLength;
            if (metadataEndLong > request.Length)
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest metadata is truncated.");
            }

            int metadataEnd = (int)metadataEndLong;
            int rawLength = request.Length - metadataEnd;
            if (rawLength > MaxManifestBytes)
            {
                return ManifestParseResult.Fail(StatusTooLarge, "Mod list is larger than 1 MiB.");
            }

            JNode metadata;
            try
            {
                string metadataText = StrictUtf8.GetString(request, 4, (int)metadataLength);
                metadata = JNode.Parse(metadataText);
            }
            catch (DecoderFallbackException)
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest metadata is not valid UTF-8 JSON.");
            }
            catch (FormatException)
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest metadata is not valid UTF-8 JSON.");
            }

            if (metadata == null || metadata.Type != JNodeType.Object)
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest metadata must be a JSON object.");
            }

            JNode versionNode = metadata["protocol_version"];
            if (versionNode == null || versionNode.Type != JNodeType.Number || versionNode.AsNumber() != ProtocolVersion)
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest protocol_version must be 1.");
            }

            string machineId = OptionalStringField(metadata, "machine_id");
            string userId = OptionalStringField(metadata, "user_id");
            string fileName = OptionalStringField(metadata, "file_name");
            string sha256 = OptionalStringField(metadata, "sha256");
            if (machineId == null || userId == null || fileName == null || sha256 == null)
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest metadata contains an invalid field.");
            }

            if (!ScaffoldingIdentityStore.IsLowerHex(machineId, ScaffoldingIdentityStore.IdHexLength)
                || !ScaffoldingIdentityStore.IsLowerHex(userId, ScaffoldingIdentityStore.IdHexLength))
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest machine_id and user_id must be 32 lowercase hex characters.");
            }

            if (!IsValidFileName(fileName))
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest file_name is invalid.");
            }

            if (!ScaffoldingIdentityStore.IsLowerHex(sha256, 64))
            {
                return ManifestParseResult.Fail(StatusInvalidRequest, "Manifest sha256 must be 64 lowercase hex characters.");
            }

            var raw = new byte[rawLength];
            if (rawLength > 0)
            {
                Buffer.BlockCopy(request, metadataEnd, raw, 0, rawLength);
            }

            string manifestError = ValidateManifestBytes(raw);
            if (manifestError != null)
            {
                return ManifestParseResult.Fail(StatusInvalidManifest, manifestError);
            }

            string actualSha256 = ComputeSha256Hex(raw);
            if (!string.Equals(actualSha256, sha256, StringComparison.Ordinal))
            {
                return ManifestParseResult.Fail(StatusHashMismatch, "Mod list SHA-256 does not match.");
            }

            return ManifestParseResult.Ok(new ParsedManifestRequest
            {
                ProtocolVersion = ProtocolVersion,
                MachineId = machineId,
                UserId = userId,
                FileName = fileName,
                Sha256 = sha256,
                RawBytes = raw,
            });
        }

        public static string ValidateManifestBytes(byte[] raw)
        {
            if (raw == null || raw.Length == 0)
            {
                return "Mod list is empty.";
            }

            string text;
            try
            {
                text = StrictUtf8.GetString(raw);
            }
            catch (DecoderFallbackException)
            {
                return "Mod list is not valid UTF-8.";
            }

            JNode value;
            try
            {
                value = JNode.Parse(text);
            }
            catch (FormatException)
            {
                return "Mod list is not valid JSON.";
            }

            if (value == null || value.Type != JNodeType.Array)
            {
                return "Mod list must be a top-level JSON array.";
            }

            if (value.Count > MaxModEntries)
            {
                return "Mod list contains more than 4096 entries.";
            }

            if (!ValidateJsonStrings(value))
            {
                return "Mod list contains a string longer than 4096 characters.";
            }

            return null;
        }

        public static ScaffoldingManifestRecord SaveManifest(ParsedManifestRequest manifest, string directory)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException("manifest");
            }

            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentNullException("directory");
            }

            string targetDirectory = Path.GetFullPath(directory);
            Directory.CreateDirectory(targetDirectory);

            string id = ScaffoldingIdentityStore.GenerateRandomHex(16);
            string savedFile = id + ".json";
            string metaFile = id + ".meta.json";
            string savedPath = Path.Combine(targetDirectory, savedFile);
            string metaPath = Path.Combine(targetDirectory, metaFile);
            string savedTempPath = Path.Combine(targetDirectory, savedFile + ".tmp");
            string metaTempPath = Path.Combine(targetDirectory, metaFile + ".tmp");

            long receivedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var record = new ScaffoldingManifestRecord
            {
                ProtocolVersion = manifest.ProtocolVersion,
                MachineId = manifest.MachineId,
                UserId = manifest.UserId,
                FileName = manifest.FileName,
                Sha256 = manifest.Sha256,
                ReceivedAt = receivedAt,
                SavedFile = savedFile,
            };

            JNode metaNode = JNode.CreateObject();
            metaNode["protocol_version"] = JNode.CreateNumber(record.ProtocolVersion);
            metaNode["machine_id"] = JNode.CreateString(record.MachineId);
            metaNode["user_id"] = JNode.CreateString(record.UserId);
            metaNode["file_name"] = JNode.CreateString(record.FileName);
            metaNode["sha256"] = JNode.CreateString(record.Sha256);
            metaNode["received_at"] = JNode.CreateNumber(record.ReceivedAt);
            metaNode["saved_file"] = JNode.CreateString(record.SavedFile);
            byte[] metaBytes = StrictUtf8.GetBytes(metaNode.Serialize());

            try
            {
                WriteNewFile(savedTempPath, manifest.RawBytes);
                WriteNewFile(metaTempPath, metaBytes);
                File.Move(savedTempPath, savedPath);
                File.Move(metaTempPath, metaPath);
                return record;
            }
            catch
            {
                TryDelete(savedTempPath);
                TryDelete(metaTempPath);
                if (File.Exists(savedPath) && !File.Exists(metaPath))
                {
                    TryDelete(savedPath);
                }

                throw;
            }
        }

        public static bool IsValidFileName(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            if (Encoding.UTF8.GetByteCount(value) > MaxFileNameBytes)
            {
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsControl(value[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public static int CountUnicodeScalars(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < value.Length; i++)
            {
                count++;
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                }
            }

            return count;
        }

        public static string ComputeSha256Hex(byte[] raw)
        {
            using (var sha = SHA256.Create())
            {
                return ScaffoldingIdentityStore.ToLowerHex(sha.ComputeHash(raw ?? new byte[0]));
            }
        }

        private static bool ValidateJsonStrings(JNode node)
        {
            if (node == null)
            {
                return true;
            }

            if (node.Type == JNodeType.String)
            {
                return CountUnicodeScalars(node.AsString()) <= MaxJsonStringChars;
            }

            if (node.Type == JNodeType.Array)
            {
                for (int i = 0; i < node.Count; i++)
                {
                    if (!ValidateJsonStrings(node.Get(i)))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (node.Type == JNodeType.Object)
            {
                foreach (KeyValuePair<string, JNode> pair in node.Properties())
                {
                    if (CountUnicodeScalars(pair.Key) > MaxJsonStringChars || !ValidateJsonStrings(pair.Value))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static string OptionalStringField(JNode obj, string name)
        {
            JNode field = obj[name];
            if (field == null || field.Type != JNodeType.String)
            {
                return null;
            }

            return field.AsString();
        }

        private static void WriteNewFile(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
        }
    }
}
