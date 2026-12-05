using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public sealed class ArchiveExtractionResult
    {
        public string RootPath { get; set; }
        public int FileCount { get; set; }
        public long TotalBytes { get; set; }
    }

    public sealed class ArchiveUpdateExtractor
    {
        public const int MaxEntries = 10000;
        public const long MaxEntryBytes = 134217728;
        public const long MaxTotalBytes = 536870912;
        public const double MaxCompressionRatio = 200;

        private readonly HashSet<string> _paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<KeyValuePair<string, int>> _permissions = new List<KeyValuePair<string, int>>();
        private string _root;
        private string _rootPrefix;
        private int _entries;
        private int _files;
        private long _totalBytes;

        public ArchiveExtractionResult Extract(string archivePath, string destinationDirectory, string package)
        {
            if (package != "zip" && package != "tar.gz") throw new NotSupportedException(L.Updates.UnsupportedArchive);
            string archive = Path.GetFullPath(archivePath);
            _root = Path.GetFullPath(destinationDirectory);
            _rootPrefix = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            _paths.Clear();
            _permissions.Clear();
            _entries = 0;
            _files = 0;
            _totalBytes = 0;
            if (Directory.Exists(_root) || File.Exists(_root)) throw new IOException(L.Updates.StagingExists);
            Directory.CreateDirectory(_root);
            if (package == "zip") ExtractZip(archive);
            else ExtractTar(archive);
            ApplyPermissions();
            return new ArchiveExtractionResult { RootPath = _root, FileCount = _files, TotalBytes = _totalBytes };
        }

        private void ExtractZip(string archivePath)
        {
            using (var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, false))
            {
                if (archive.Entries.Count > MaxEntries) throw new InvalidDataException(L.Updates.ArchiveTooLarge);
                for (int i = 0; i < archive.Entries.Count; i++)
                {
                    ZipArchiveEntry entry = archive.Entries[i];
                    CountEntry();
                    bool directory = entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal);
                    int mode = (int)((uint)ExternalAttributes(entry) >> 16);
                    int kind = mode & 0xF000;
                    if (kind == 0xA000 || (kind != 0 && kind != 0x8000 && kind != 0x4000))
                    {
                        throw new InvalidDataException(L.Updates.ArchiveLinksRejected);
                    }

                    string output = OutputPath(entry.FullName, directory);
                    if (output == null) continue;
                    if (entry.Length < 0 || entry.Length > MaxEntryBytes || _totalBytes + entry.Length > MaxTotalBytes)
                    {
                        throw new InvalidDataException(L.Updates.ArchiveTooLarge);
                    }

                    if (!directory && entry.Length > 0)
                    {
                        if (entry.CompressedLength <= 0 || (double)entry.Length / entry.CompressedLength > MaxCompressionRatio)
                        {
                            throw new InvalidDataException(L.Updates.ArchiveRatioRejected);
                        }
                    }

                    if (directory)
                    {
                        Directory.CreateDirectory(output);
                        continue;
                    }

                    EnsureParent(output);
                    using (var input = entry.Open())
                    using (var target = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        CopyLimited(input, target, entry.Length, false);
                    }

                    AddPermission(output, mode);
                }

                if (_totalBytes > stream.Length * (long)MaxCompressionRatio) throw new InvalidDataException(L.Updates.ArchiveRatioRejected);
            }
        }

        private static int ExternalAttributes(ZipArchiveEntry entry)
        {
            try
            {
                var property = entry.GetType().GetProperty("ExternalAttributes");
                if (property == null)
                {
                    return 0;
                }

                object value = property.GetValue(entry);
                return value is int ? (int)value : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private void ExtractTar(string archivePath)
        {
            using (var file = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                string longName = null;
                string paxName = null;
                long? paxSize = null;
                var header = new byte[512];
                while (true)
                {
                    if (!ReadBlock(gzip, header, true)) break;
                    if (IsZeroBlock(header)) break;
                    ValidateChecksum(header);
                    CountEntry();
                    string name = TarString(header, 0, 100);
                    string prefix = TarString(header, 345, 155);
                    if (prefix.Length != 0) name = prefix + "/" + name;
                    long size = TarOctal(header, 124, 12);
                    int mode = (int)TarOctal(header, 100, 8);
                    byte type = header[156];
                    if (paxSize.HasValue) size = paxSize.Value;
                    if (paxName != null) name = paxName;
                    if (longName != null) name = longName;
                    paxName = null;
                    paxSize = null;
                    longName = null;
                    if (size < 0 || size > MaxEntryBytes) throw new InvalidDataException(L.Updates.ArchiveTooLarge);

                    if (type == (byte)'x' || type == (byte)'g')
                    {
                        byte[] metadata = ReadMetadata(gzip, size);
                        if (type == (byte)'x') ParsePax(metadata, ref paxName, ref paxSize);
                        ReadPadding(gzip, size);
                        continue;
                    }

                    if (type == (byte)'L')
                    {
                        longName = Encoding.UTF8.GetString(ReadMetadata(gzip, size)).TrimEnd('\0', '\n');
                        ReadPadding(gzip, size);
                        continue;
                    }

                    if (type == (byte)'1' || type == (byte)'2' || type == (byte)'K') throw new InvalidDataException(L.Updates.ArchiveLinksRejected);
                    bool directory = type == (byte)'5';
                    if (!directory && type != 0 && type != (byte)'0') throw new InvalidDataException(L.Updates.ArchiveSpecialFileRejected);
                    string output = OutputPath(name, directory);
                    if (output == null)
                    {
                        SkipExactly(gzip, size);
                        ReadPadding(gzip, size);
                        continue;
                    }
                    if (directory)
                    {
                        Directory.CreateDirectory(output);
                        SkipExactly(gzip, size);
                    }
                    else
                    {
                        if (_totalBytes + size > MaxTotalBytes) throw new InvalidDataException(L.Updates.ArchiveTooLarge);
                        EnsureParent(output);
                        using (var target = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            CopyLimited(gzip, target, size, true);
                        }

                        AddPermission(output, mode);
                    }

                    ReadPadding(gzip, size);
                }

                if (_totalBytes > file.Position * (long)MaxCompressionRatio) throw new InvalidDataException(L.Updates.ArchiveRatioRejected);
            }
        }

        private string OutputPath(string name, bool directory)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOf('\0') >= 0) throw new InvalidDataException(L.Updates.ArchivePathRejected);
            string portable = name.Replace('\\', '/');
            if (portable.StartsWith("/", StringComparison.Ordinal) || portable.IndexOf(':') >= 0)
            {
                throw new InvalidDataException(L.Updates.ArchivePathRejected);
            }

            while (portable.StartsWith("./", StringComparison.Ordinal))
            {
                portable = portable.Substring(2);
            }

            if (portable == "." || portable.Length == 0)
            {
                if (directory) return null;
                throw new InvalidDataException(L.Updates.ArchivePathRejected);
            }

            string[] parts = portable.Split('/');
            var clean = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length == 0 && i == parts.Length - 1 && directory) continue;
                if (part.Length == 0 || part == "." || part == "..") throw new InvalidDataException(L.Updates.ArchivePathRejected);
                for (int c = 0; c < part.Length; c++) if (char.IsControl(part[c])) throw new InvalidDataException(L.Updates.ArchivePathRejected);
                clean.Add(part);
            }

            if (clean.Count == 0)
            {
                if (directory) return null;
                throw new InvalidDataException(L.Updates.ArchivePathRejected);
            }
            string output = _root;
            for (int i = 0; i < clean.Count; i++) output = Path.Combine(output, clean[i]);
            output = Path.GetFullPath(output);
            if (!output.StartsWith(_rootPrefix, PlatformInfo.PathComparison)) throw new InvalidDataException(L.Updates.ArchivePathRejected);
            if (!_paths.Add(output)) throw new InvalidDataException(L.Updates.ArchivePathRejected);
            return output;
        }

        private void CopyLimited(Stream input, Stream target, long declaredSize, bool stopAtDeclaredSize)
        {
            var buffer = new byte[1 << 16];
            long written = 0;
            while (!stopAtDeclaredSize || written < declaredSize)
            {
                int wanted = stopAtDeclaredSize
                    ? (int)Math.Min(buffer.Length, declaredSize - written)
                    : buffer.Length;
                int read = input.Read(buffer, 0, wanted);
                if (read <= 0) break;
                written += read;
                if (written > declaredSize || written > MaxEntryBytes || _totalBytes + written > MaxTotalBytes)
                {
                    throw new InvalidDataException(L.Updates.ArchiveTooLarge);
                }

                target.Write(buffer, 0, read);
            }

            if (written != declaredSize) throw new InvalidDataException(L.Updates.ArchiveTooLarge);
            _totalBytes += written;
            _files++;
        }

        private static byte[] ReadMetadata(Stream input, long size)
        {
            if (size < 0 || size > MaxEntryBytes) throw new InvalidDataException(L.Updates.ArchiveTooLarge);
            var bytes = new byte[(int)size];
            if (!ReadBlock(input, bytes, false)) throw new InvalidDataException(L.Updates.InvalidArchive);
            return bytes;
        }

        private static void ParsePax(byte[] data, ref string path, ref long? size)
        {
            int offset = 0;
            while (offset < data.Length)
            {
                int space = Array.IndexOf(data, (byte)' ', offset);
                if (space < 0) throw new InvalidDataException(L.Updates.InvalidArchive);
                int length = int.Parse(Encoding.ASCII.GetString(data, offset, space - offset), CultureInfo.InvariantCulture);
                if (length <= 0 || offset + length > data.Length) throw new InvalidDataException(L.Updates.InvalidArchive);
                string record = Encoding.UTF8.GetString(data, space + 1, offset + length - space - 2);
                if (record.StartsWith("path=", StringComparison.Ordinal)) path = record.Substring(5);
                if (record.StartsWith("size=", StringComparison.Ordinal)) size = long.Parse(record.Substring(5), CultureInfo.InvariantCulture);
                offset += length;
            }
        }

        private static void EnsureParent(string output)
        {
            string parent = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        }

        private void CountEntry()
        {
            _entries++;
            if (_entries > MaxEntries) throw new InvalidDataException(L.Updates.ArchiveTooLarge);
        }

        private void AddPermission(string path, int mode)
        {
            int permissions = mode & 0x1FF;
            if (permissions != 0) _permissions.Add(new KeyValuePair<string, int>(path, permissions));
        }

        private void ApplyPermissions()
        {
            if (PlatformInfo.IsWindows) return;
            for (int i = 0; i < _permissions.Count; i++)
            {
                string mode = Convert.ToString(_permissions[i].Value, 8);
                var start = new ProcessStartInfo
                {
                    FileName = "/bin/chmod",
                    Arguments = mode + " \"" + _permissions[i].Key.Replace("\"", "\\\"") + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using (Process process = Process.Start(start))
                {
                    if (process == null) throw new InvalidOperationException(L.Updates.HelperStartFailed);
                    process.WaitForExit();
                    if (process.ExitCode != 0) throw new InvalidDataException(L.Updates.PermissionApplyFailed);
                }
            }
        }

        private static bool ReadBlock(Stream input, byte[] buffer, bool allowEnd)
        {
            int offset = 0;
            while (offset < buffer.Length)
            {
                int read = input.Read(buffer, offset, buffer.Length - offset);
                if (read <= 0)
                {
                    if (allowEnd && offset == 0) return false;
                    throw new InvalidDataException(L.Updates.InvalidArchive);
                }

                offset += read;
            }

            return true;
        }

        private static void SkipExactly(Stream input, long count)
        {
            var buffer = new byte[512];
            while (count > 0)
            {
                int wanted = (int)Math.Min(buffer.Length, count);
                int read = input.Read(buffer, 0, wanted);
                if (read <= 0) throw new InvalidDataException(L.Updates.InvalidArchive);
                count -= read;
            }
        }

        private static void ReadPadding(Stream input, long size)
        {
            long padding = (512 - size % 512) % 512;
            SkipExactly(input, padding);
        }

        private static bool IsZeroBlock(byte[] header)
        {
            for (int i = 0; i < header.Length; i++) if (header[i] != 0) return false;
            return true;
        }

        private static void ValidateChecksum(byte[] header)
        {
            long expected = TarOctal(header, 148, 8);
            long actual = 0;
            for (int i = 0; i < header.Length; i++) actual += i >= 148 && i < 156 ? (byte)' ' : header[i];
            if (expected != actual) throw new InvalidDataException(L.Updates.InvalidArchive);
        }

        private static long TarOctal(byte[] header, int offset, int length)
        {
            var builder = new StringBuilder();
            for (int i = offset; i < offset + length; i++)
            {
                char c = (char)header[i];
                if (c >= '0' && c <= '7') builder.Append(c);
                else if (builder.Length != 0) break;
            }

            if (builder.Length == 0) return 0;
            return Convert.ToInt64(builder.ToString(), 8);
        }

        private static string TarString(byte[] header, int offset, int length)
        {
            int end = offset;
            while (end < offset + length && header[end] != 0) end++;
            return Encoding.UTF8.GetString(header, offset, end - offset);
        }
    }
}
