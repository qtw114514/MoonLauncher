using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Content
{
    // 本地 mods / 资源包扫描与启停、删除；写操作必须位于目标根目录内且不操作符号链接
    public class LocalContentService
    {
        public const string DisabledSuffix = ".disabled";

        public virtual List<LocalContentEntry> ScanMods(string rootDir)
        {
            var result = new List<LocalContentEntry>();
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
            {
                return result;
            }

            string root = Path.GetFullPath(rootDir);
            foreach (string path in Directory.GetFiles(root))
            {
                string logical = StripDisabled(Path.GetFileName(path));
                if (!logical.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || IsReparsePoint(path))
                {
                    continue;
                }

                LocalModItem meta = LocalContent.ReadFile(path);
                result.Add(new LocalContentEntry
                {
                    RootPath = root,
                    FilePath = path,
                    Kind = LocalContentKind.Mod,
                    IsDirectory = false,
                    Enabled = !HasDisabledSuffix(path),
                    Size = meta.Size,
                    DisplayName = meta.DisplayName,
                    LoadError = meta.LoadError,
                    Icon = meta.Icon,
                });
            }

            SortEntries(result);
            return result;
        }

        public virtual List<LocalContentEntry> ScanPacks(string rootDir, LocalContentKind kind)
        {
            if (kind != LocalContentKind.ResourcePack && kind != LocalContentKind.ShaderPack)
            {
                throw new ArgumentOutOfRangeException("kind");
            }

            var result = new List<LocalContentEntry>();
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
            {
                return result;
            }

            string root = Path.GetFullPath(rootDir);
            foreach (string path in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(path);
                FileAttributes attributes = File.GetAttributes(path);
                if (string.IsNullOrWhiteSpace(name)
                    || (attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) != 0)
                {
                    continue;
                }

                result.Add(new LocalContentEntry
                {
                    RootPath = root,
                    FilePath = path,
                    Kind = kind,
                    IsDirectory = true,
                    Enabled = !HasDisabledSuffix(path),
                    Size = CalculateDirectorySize(path),
                    DisplayName = StripDisabled(name),
                    Icon = ReadFileIcon(Path.Combine(path, "pack.png")) ?? ReadFileIcon(Path.Combine(path, "icon.png")),
                });
            }

            foreach (string path in Directory.GetFiles(root))
            {
                string logical = StripDisabled(Path.GetFileName(path));
                if (!logical.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || IsReparsePoint(path))
                {
                    continue;
                }

                long size = 0;
                byte[] icon = null;
                try
                {
                    size = new FileInfo(path).Length;
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read))
                    {
                        icon = ModJarMeta.ReadPackIcon(zip);
                    }
                }
                catch (Exception)
                {
                }

                result.Add(new LocalContentEntry
                {
                    RootPath = root,
                    FilePath = path,
                    Kind = kind,
                    IsDirectory = false,
                    Enabled = !HasDisabledSuffix(path),
                    Size = size,
                    DisplayName = Path.GetFileNameWithoutExtension(logical),
                    Icon = icon,
                });
            }

            SortEntries(result);
            return result;
        }

        private static byte[] ReadFileIcon(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0 || info.Length > 2 * 1024 * 1024)
                {
                    return null;
                }

                return File.ReadAllBytes(path);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // xxx.jar ↔ xxx.jar.disabled；资源包目录同理。重名时抛错，绝不覆盖已有文件或目录
        public virtual string SetEnabled(LocalContentEntry entry, bool enabled)
        {
            if (entry == null)
            {
                throw new ArgumentNullException("entry");
            }

            string source = EnsureInsideRoot(entry.RootPath, entry.FilePath);
            if (IsReparsePoint(source))
            {
                throw new IOException(string.Format(L.Content.Local.SymlinkNotSupported, Path.GetFileName(source)));
            }

            bool isDirectory = Directory.Exists(source);
            if (!isDirectory && !File.Exists(source))
            {
                throw new FileNotFoundException("Local content entry no longer exists.", source);
            }

            if (entry.Enabled == enabled)
            {
                return source;
            }

            string target = enabled ? StripDisabled(source) : source + DisabledSuffix;
            target = EnsureInsideRoot(entry.RootPath, target);
            if (EntryExists(target))
            {
                throw new IOException(string.Format(L.Content.Mod.Duplicate, Path.GetFileName(target)));
            }

            if (isDirectory)
            {
                Directory.Move(source, target);
            }
            else
            {
                File.Move(source, target);
            }

            entry.FilePath = target;
            entry.Enabled = enabled;
            return target;
        }

        public virtual void Delete(LocalContentEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException("entry");
            }

            string path = EnsureInsideRoot(entry.RootPath, entry.FilePath);
            if (IsReparsePoint(path))
            {
                throw new IOException(string.Format(L.Content.Local.SymlinkNotSupported, Path.GetFileName(path)));
            }

            if (Directory.Exists(path))
            {
                DeleteDirectorySafe(path);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        public static string EnsureInsideRoot(string rootDir, string path)
        {
            if (string.IsNullOrWhiteSpace(rootDir))
            {
                throw new ArgumentException("Root directory is required.", "rootDir");
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Path is required.", "path");
            }

            string root = Path.GetFullPath(rootDir);
            string full = Path.GetFullPath(path);
            string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                || root.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? root
                : root + Path.DirectorySeparatorChar;

            if (!full.StartsWith(rootWithSeparator, PlatformInfo.PathComparison))
            {
                throw new IOException(string.Format(L.Content.Local.PathOutsideRoot, full));
            }

            return full;
        }

        internal static bool IsReparsePoint(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool EntryExists(string path)
        {
            return File.Exists(path) || Directory.Exists(path) || IsReparsePoint(path);
        }

        private static bool HasDisabledSuffix(string path)
        {
            return path.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase);
        }

        private static string StripDisabled(string value)
        {
            return HasDisabledSuffix(value) ? value.Substring(0, value.Length - DisabledSuffix.Length) : value;
        }

        private static long CalculateDirectorySize(string path)
        {
            long total = 0;
            foreach (string file in Directory.GetFiles(path))
            {
                try
                {
                    if (!IsReparsePoint(file))
                    {
                        total += new FileInfo(file).Length;
                    }
                }
                catch (Exception)
                {
                }
            }

            foreach (string dir in Directory.GetDirectories(path))
            {
                try
                {
                    if (!IsReparsePoint(dir))
                    {
                        total += CalculateDirectorySize(dir);
                    }
                }
                catch (Exception)
                {
                }
            }

            return total;
        }

        private static void DeleteDirectorySafe(string path)
        {
            foreach (string dir in Directory.GetDirectories(path))
            {
                if (IsReparsePoint(dir))
                {
                    // 仅删除联接点/符号链接本身（非递归），不进入外部目标
                    Directory.Delete(dir, false);
                }
                else
                {
                    DeleteDirectorySafe(dir);
                }
            }

            foreach (string file in Directory.GetFiles(path))
            {
                File.Delete(file);
            }

            Directory.Delete(path, false);
        }

        private static void SortEntries(List<LocalContentEntry> entries)
        {
            entries.Sort((a, b) => string.Compare(a.FileName, b.FileName, StringComparison.CurrentCultureIgnoreCase));
        }
    }
}
