using System;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game
{
    internal static class ZipSafety
    {
        internal static void ValidateArchive(ZipArchive zip, int maxEntries, long maxEntryBytes, long maxTotalBytes, double maxCompressionRatio)
        {
            if (zip.Entries.Count > maxEntries)
            {
                throw new InvalidDataException(L.Game.ProcessorOutputInvalid);
            }

            long declaredTotal = 0;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (entry.Length < 0 || entry.Length > maxEntryBytes)
                {
                    throw new InvalidDataException(L.Game.ProcessorOutputInvalid);
                }

                declaredTotal += entry.Length;
                if (declaredTotal > maxTotalBytes)
                {
                    throw new InvalidDataException(L.Game.ProcessorOutputInvalid);
                }

                if (entry.Length > 0 && (entry.CompressedLength <= 0 || entry.Length / (double)entry.CompressedLength > maxCompressionRatio))
                {
                    throw new InvalidDataException(L.Game.ProcessorOutputInvalid);
                }
            }
        }

        internal static long CopyEntryBounded(ZipArchiveEntry entry, Stream output, long maxEntryBytes, long totalBytes, long maxTotalBytes)
        {
            long written = 0;
            using (Stream input = entry.Open())
            {
                var buffer = new byte[65536];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    written += read;
                    if (written > maxEntryBytes || totalBytes + written > maxTotalBytes)
                    {
                        throw new InvalidDataException(L.Game.ProcessorOutputInvalid);
                    }

                    output.Write(buffer, 0, read);
                }
            }

            return written;
        }

        internal static string ReadEntryTextBounded(ZipArchiveEntry entry, long maxEntryBytes)
        {
            using (var memory = new MemoryStream())
            {
                long total = CopyEntryBounded(entry, memory, maxEntryBytes, 0, maxEntryBytes);
                if (total == 0)
                {
                    return string.Empty;
                }

                using (var stream = new MemoryStream(memory.ToArray()))
                using (var reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        internal static void ExtractToFileBounded(ZipArchiveEntry entry, string targetPath, long maxEntryBytes, ref long totalBytes, long maxTotalBytes)
        {
            string parent = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            try
            {
                using (var output = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    totalBytes += CopyEntryBounded(entry, output, maxEntryBytes, totalBytes, maxTotalBytes);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(targetPath))
                    {
                        File.Delete(targetPath);
                    }
                }
                catch (Exception)
                {
                }

                throw;
            }
        }
    }
}
