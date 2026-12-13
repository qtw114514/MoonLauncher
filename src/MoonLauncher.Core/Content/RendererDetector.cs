using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace MoonLauncher.Core.Content
{
    public enum RendererKind
    {
        Sodium,
        Iris,
        OptiFine,
    }

    public sealed class RendererInstallation
    {
        public RendererKind Kind { get; internal set; }

        public LocalContentEntry Entry { get; internal set; }
    }

    // 优先读取 fabric.mod.json / quilt.mod.json 等元数据 id；元数据不可读时回退保守的文件名匹配
    public static class RendererDetector
    {
        public static List<RendererInstallation> Detect(string modsDir)
        {
            var result = new List<RendererInstallation>();
            if (string.IsNullOrEmpty(modsDir) || !Directory.Exists(modsDir))
            {
                return result;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(modsDir);
            }
            catch (Exception)
            {
                return result;
            }

            Array values = Enum.GetValues(typeof(RendererKind));
            foreach (RendererKind kind in values)
            {
                LocalContentEntry best = null;
                foreach (string path in files)
                {
                    string name = Path.GetFileName(path);
                    if (!IsJar(name) || LocalContentService.IsReparsePoint(path) || !Matches(path, kind))
                    {
                        continue;
                    }

                    var candidate = new LocalContentEntry
                    {
                        RootPath = Path.GetFullPath(modsDir),
                        FilePath = path,
                        Kind = LocalContentKind.Mod,
                        Enabled = !name.EndsWith(LocalContentService.DisabledSuffix, StringComparison.OrdinalIgnoreCase),
                    };
                    if (best == null || (!best.Enabled && candidate.Enabled))
                    {
                        best = candidate;
                    }
                }

                if (best != null)
                {
                    result.Add(new RendererInstallation { Kind = kind, Entry = best });
                }
            }

            return result;
        }

        private static bool Matches(string path, RendererKind kind)
        {
            string expected = kind.ToString();
            string id;
            if (TryReadModId(path, out id) && !string.IsNullOrEmpty(id))
            {
                return string.Equals(id, expected, StringComparison.OrdinalIgnoreCase);
            }

            return MatchesFileName(Path.GetFileName(path), expected);
        }

        private static bool TryReadModId(string path, out string id)
        {
            id = null;
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    id = ModJarMeta.ReadModId(zip);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsJar(string name)
        {
            string logical = name.EndsWith(LocalContentService.DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - LocalContentService.DisabledSuffix.Length)
                : name;
            return logical.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
        }

        private static bool MatchesFileName(string fileName, string id)
        {
            string stem = fileName.EndsWith(LocalContentService.DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                ? fileName.Substring(0, fileName.Length - LocalContentService.DisabledSuffix.Length)
                : fileName;
            if (stem.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            {
                stem = stem.Substring(0, stem.Length - 4);
            }

            stem = stem.ToLowerInvariant();
            id = id.ToLowerInvariant();
            if (stem == id)
            {
                return true;
            }

            if (!stem.StartsWith(id, StringComparison.Ordinal))
            {
                return false;
            }

            string rest = stem.Substring(id.Length);
            if (rest.StartsWith("-fabric", StringComparison.Ordinal)
                || rest.StartsWith("-quilt", StringComparison.Ordinal)
                || rest.StartsWith("-forge", StringComparison.Ordinal)
                || rest.StartsWith("-neoforge", StringComparison.Ordinal))
            {
                return true;
            }

            if (rest.Length < 2 || (rest[0] != '-' && rest[0] != '_' && rest[0] != '.' && rest[0] != '+'))
            {
                return false;
            }

            char next = rest[1];
            return (next >= '0' && next <= '9') || next == 'v' || next == 'm' || next == '+';
        }
    }
}
