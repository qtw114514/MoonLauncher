using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Tests.Content
{
    internal static class ContentTestFiles
    {
        internal static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-content-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        // 每个 entry 的内容为 text；entry 名用 / 分隔
        internal static void WriteZip(string path, params KeyValuePair<string, string>[] entries)
        {
            using (var stream = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var entry in entries)
                {
                    ZipArchiveEntry item = zip.CreateEntry(entry.Key);
                    using (var writer = new StreamWriter(item.Open(), new UTF8Encoding(false)))
                    {
                        writer.Write(entry.Value);
                    }
                }
            }
        }

        internal static void WriteZipBytes(string path, params KeyValuePair<string, byte[]>[] entries)
        {
            using (var stream = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var entry in entries)
                {
                    ZipArchiveEntry item = zip.CreateEntry(entry.Key);
                    using (Stream target = item.Open())
                    {
                        target.Write(entry.Value, 0, entry.Value.Length);
                    }
                }
            }
        }

        internal static void WriteJar(string path, string metaEntry, string metaJson)
        {
            WriteZip(path, new KeyValuePair<string, string>(metaEntry, metaJson));
        }

        internal static void WriteVersion(GameRepo repo, string id, string extraJson)
        {
            string dir = repo.VersionDir(id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(
                Path.Combine(dir, id + ".json"),
                "{\"id\":\"" + id + "\",\"type\":\"release\"" + extraJson + "}");
        }

        internal static string Sha1Hex(byte[] bytes)
        {
            return FileHash.Sha1Hex(bytes).ToLowerInvariant();
        }
    }
}
