using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Nbt;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Worlds
{
    // 存档扫描、level.dat 元数据读取、备份与删除；所有写操作限制在 saves 根目录内且不跟随符号链接
    public class WorldService
    {
        public virtual List<WorldEntry> Scan(string savesDir)
        {
            var result = new List<WorldEntry>();
            if (string.IsNullOrEmpty(savesDir) || !Directory.Exists(savesDir))
            {
                return result;
            }

            string root = Path.GetFullPath(savesDir);
            foreach (string path in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(path);
                if (string.IsNullOrEmpty(name) || IsReparsePoint(path))
                {
                    continue;
                }

                var entry = new WorldEntry
                {
                    DirectoryName = name,
                    DirectoryPath = path,
                    LevelName = name,
                    VersionName = null,
                    HasLevelDat = false,
                    HasError = false,
                };
                ReadMetadata(entry);
                result.Add(entry);
            }

            result.Sort((a, b) => string.Compare(a.DirectoryName, b.DirectoryName, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        public virtual string Backup(string savesDir, string versionDir, string worldDirectoryName)
        {
            return Backup(savesDir, versionDir, worldDirectoryName, null);
        }

        public virtual string Backup(string savesDir, string versionDir, string worldDirectoryName, Func<bool> isRunning)
        {
            string worldPath = EnsureWorldPath(savesDir, worldDirectoryName);
            if ((isRunning != null && isRunning())
                || LaunchService.IsGameRunningForSavesDirectory(savesDir)
                || IsSessionLockHeld(worldPath))
            {
                throw new IOException(L.Launch.AlreadyRunning);
            }

            if (string.IsNullOrWhiteSpace(versionDir))
            {
                throw new ArgumentException("Version directory is required.", "versionDir");
            }

            string backupsDir = Path.Combine(Path.GetFullPath(versionDir), "backups");
            if (IsReparsePoint(backupsDir))
            {
                throw new IOException(string.Format(L.Content.Local.SymlinkNotSupported, backupsDir));
            }

            Directory.CreateDirectory(backupsDir);
            string safeBase = SanitizeFileName(worldDirectoryName);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string target = null;
            for (int attempt = 0; attempt < 100; attempt++)
            {
                string candidate = Path.Combine(backupsDir,
                    attempt == 0 ? safeBase + "-" + stamp + ".zip" : safeBase + "-" + stamp + "-" + attempt + ".zip");
                if (!File.Exists(candidate) && !Directory.Exists(candidate))
                {
                    target = candidate;
                    break;
                }
            }

            if (target == null)
            {
                throw new IOException(L.VersionSettings.WorldBackupConflict);
            }

            string tempPath = target + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    AddDirectoryToZip(zip, worldPath, worldDirectoryName, 0);
                }

                File.Move(tempPath, target);
                return target;
            }
            catch
            {
                TryDeleteFile(tempPath);
                throw;
            }
        }

        public virtual bool Delete(string savesDir, string worldDirectoryName, Func<string, bool> tryRecycle)
        {
            string worldPath = EnsureWorldPath(savesDir, worldDirectoryName);
            if (tryRecycle != null)
            {
                try
                {
                    if (tryRecycle(worldPath))
                    {
                        return true;
                    }
                }
                catch (Exception)
                {
                }
            }

            DeleteDirectorySafe(worldPath);
            return false;
        }

        public static string EnsureWorldPath(string savesDir, string worldDirectoryName)
        {
            if (string.IsNullOrWhiteSpace(worldDirectoryName)
                || worldDirectoryName == "."
                || worldDirectoryName == ".."
                || Path.GetFileName(worldDirectoryName) != worldDirectoryName
                || worldDirectoryName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new IOException(string.Format(L.Content.Local.PathOutsideRoot, worldDirectoryName ?? string.Empty));
            }

            string root = Path.GetFullPath(savesDir);
            string full = LocalContentService.EnsureInsideRoot(root, Path.Combine(root, worldDirectoryName));
            if (!Directory.Exists(full))
            {
                throw new DirectoryNotFoundException(string.Format(L.VersionSettings.WorldNotFound, worldDirectoryName));
            }

            if (IsReparsePoint(full))
            {
                throw new IOException(string.Format(L.Content.Local.SymlinkNotSupported, worldDirectoryName));
            }

            return full;
        }

        private static void ReadMetadata(WorldEntry entry)
        {
            string levelDat = Path.Combine(entry.DirectoryPath, "level.dat");
            if (!File.Exists(levelDat))
            {
                return;
            }

            try
            {
                using (var stream = new FileStream(levelDat, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    NbtValue root = NbtCodec.ReadGzip(stream);
                    NbtValue data = root["Data"];
                    if (data == null || data.Type != NbtTagType.Compound)
                    {
                        entry.HasError = true;
                        return;
                    }

                    NbtValue levelName = data["LevelName"];
                    if (levelName != null && levelName.Type == NbtTagType.String && !string.IsNullOrWhiteSpace(levelName.StringValue))
                    {
                        entry.LevelName = levelName.StringValue;
                    }

                    NbtValue version = data["Version"];
                    NbtValue versionName = version != null && version.Type == NbtTagType.Compound ? version["Name"] : null;
                    if (versionName != null && versionName.Type == NbtTagType.String && !string.IsNullOrWhiteSpace(versionName.StringValue))
                    {
                        entry.VersionName = versionName.StringValue;
                    }

                    entry.HasLevelDat = true;
                }
            }
            catch (Exception)
            {
                entry.HasError = true;
            }
        }

        private static void AddDirectoryToZip(ZipArchive zip, string directory, string relativePrefix, int depth)
        {
            if (depth > 64) throw new IOException("World directory nesting is too deep.");

            foreach (string file in Directory.GetFiles(directory))
            {
                if (IsReparsePoint(file)) continue;
                string relative = relativePrefix + "/" + Path.GetFileName(file);
                ZipArchiveEntry entry = zip.CreateEntry(relative.Replace('\\', '/'));
                using (var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var destination = entry.Open())
                {
                    source.CopyTo(destination);
                }
            }

            foreach (string subDir in Directory.GetDirectories(directory))
            {
                // 跳过符号链接/联接点，绝不把外部目录打进备份
                if (IsReparsePoint(subDir)) continue;
                string relative = relativePrefix + "/" + Path.GetFileName(subDir);
                AddDirectoryToZip(zip, subDir, relative, depth + 1);
            }
        }

        private static void DeleteDirectorySafe(string path)
        {
            foreach (string dir in Directory.GetDirectories(path))
            {
                if (IsReparsePoint(dir))
                {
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

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = new char[name.Length];
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                chars[i] = Array.IndexOf(invalid, c) >= 0 ? '_' : c;
            }

            string cleaned = new string(chars).TrimEnd('.', ' ');
            return cleaned.Length == 0 ? "world" : cleaned;
        }

        private static bool IsSessionLockHeld(string worldPath)
        {
            string lockPath = Path.Combine(worldPath, "session.lock");
            if (!File.Exists(lockPath))
            {
                return false;
            }

            try
            {
                using (new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    return false;
                }
            }
            catch (IOException)
            {
                return true;
            }
        }

        private static bool IsReparsePoint(string path)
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

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
            }
        }
    }
}
