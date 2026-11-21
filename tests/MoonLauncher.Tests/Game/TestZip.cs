using System.IO;
using System.IO.Compression;
using System.Text;

namespace MoonLauncher.Tests.Game
{
    internal static class TestZip
    {
        // 每个 entry 的内容就是 entry 名本身，断言时可直接比对
        internal static byte[] Build(params string[] entryNames)
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    foreach (string name in entryNames)
                    {
                        ZipArchiveEntry entry = zip.CreateEntry(name);
                        using (var writer = new StreamWriter(entry.Open(), Encoding.UTF8))
                        {
                            writer.Write(name);
                        }
                    }
                }

                return stream.ToArray();
            }
        }
    }
}
