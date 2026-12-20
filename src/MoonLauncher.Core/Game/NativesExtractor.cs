using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    // 原生库解压与平台校验；旧版本安装目录没有标记时按当前架构重解压
    internal static class NativesExtractor
    {
        private const string MarkerName = ".moonlauncher-natives";
        private const int MaxEntries = 10000;
        private const long MaxEntryBytes = 256L * 1024 * 1024;
        private const long MaxTotalBytes = 1024L * 1024 * 1024;
        private const double MaxCompressionRatio = 200;

        private static readonly string[] NativeExtensions = { ".dll", ".so", ".dylib", ".jnilib" };

        public static void EnsureCurrentPlatform(GameRepo repo, VersionInfo info, bool force)
        {
            if (repo == null || info == null)
            {
                return;
            }

            string nativesRoot = repo.NativesDir(info.Id);
            string markerPath = Path.Combine(nativesRoot, MarkerName);
            string librarySubdir = NativeLibrarySubdir(info);
            string marker = PlatformInfo.Arch + "|" + LaunchRules.CurrentOsName + "|" + librarySubdir;
            string nativesDir = librarySubdir.Length == 0 ? nativesRoot : Path.Combine(nativesRoot, librarySubdir);
            if (!force && ShouldSkip(markerPath, marker) && HasExpectedNatives(repo, info, nativesDir))
            {
                return;
            }

            string stagingRoot = nativesRoot + ".staging-" + Guid.NewGuid().ToString("N");
            string stagingDir = librarySubdir.Length == 0 ? stagingRoot : Path.Combine(stagingRoot, librarySubdir);
            Directory.CreateDirectory(stagingDir);
            string failure = null;
            try
            {
                for (int i = 0; i < info.Libraries.Count; i++)
                {
                    Library lib = info.Libraries[i];
                    if (!lib.IsNativeForCurrentPlatform)
                    {
                        continue;
                    }

                    RemoteFile artifact = lib.IsLegacyNative ? lib.NativeArtifact(repo.LibrariesDir) : lib.MainArtifact(repo.LibrariesDir);
                    if (artifact == null || !File.Exists(artifact.LocalPath))
                    {
                        Log.Warn("native jar missing: " + (lib.Name ?? "?"));
                        failure = failure ?? (lib.Name ?? "?");
                        continue;
                    }

                    List<string> excludes = ReadExcludes(lib);
                    try
                    {
                        Extract(artifact.LocalPath, stagingDir, excludes);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("extract natives failed " + artifact.LocalPath + ": " + ex.Message);
                        failure = failure ?? (lib.Name ?? artifact.LocalPath);
                    }
                }

                if (failure != null)
                {
                    throw new IOException(L.Game.NativesFailed + " (" + failure + ")");
                }

                File.WriteAllText(Path.Combine(stagingRoot, MarkerName), marker);
                ReplaceDirectoryAtomically(stagingRoot, nativesRoot);
                stagingRoot = null;
            }
            finally
            {
                if (stagingRoot != null)
                {
                    TryDeleteDir(stagingRoot);
                }
            }
        }

        private static void ReplaceDirectoryAtomically(string stagingRoot, string targetRoot)
        {
            string parent = Path.GetDirectoryName(targetRoot);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            string backupRoot = null;
            if (Directory.Exists(targetRoot))
            {
                backupRoot = targetRoot + ".old-" + Guid.NewGuid().ToString("N");
                Directory.Move(targetRoot, backupRoot);
            }

            try
            {
                Directory.Move(stagingRoot, targetRoot);
            }
            catch
            {
                if (backupRoot != null && Directory.Exists(backupRoot) && !Directory.Exists(targetRoot))
                {
                    try
                    {
                        Directory.Move(backupRoot, targetRoot);
                    }
                    catch (Exception)
                    {
                    }
                }

                throw;
            }

            if (backupRoot != null)
            {
                TryDeleteDir(backupRoot);
            }
        }

        // 26.x 的 jvm 参数把 java.library.path 指到 ${natives_directory}/java；
        // 旧版本直接使用 ${natives_directory} 根目录
        private static string NativeLibrarySubdir(VersionInfo info)
        {
            JNode jvm = JsonFields.Nav(info.Arguments, "jvm");
            if (jvm == null || jvm.Type != JNodeType.Array)
            {
                return string.Empty;
            }

            for (int i = 0; i < jvm.Count; i++)
            {
                JNode item = jvm.Get(i);
                if (item == null)
                {
                    continue;
                }

                if (item.Type == JNodeType.String)
                {
                    if (UsesNestedJavaDirectory(item.AsString()))
                    {
                        return "java";
                    }

                    continue;
                }

                JNode value = JsonFields.Nav(item, "value");
                if (value == null)
                {
                    continue;
                }

                if (value.Type == JNodeType.String && UsesNestedJavaDirectory(value.AsString()))
                {
                    return "java";
                }

                if (value.Type == JNodeType.Array)
                {
                    for (int j = 0; j < value.Count; j++)
                    {
                        JNode part = value.Get(j);
                        if (part != null && part.Type == JNodeType.String && UsesNestedJavaDirectory(part.AsString()))
                        {
                            return "java";
                        }
                    }
                }
            }

            return string.Empty;
        }

        private static bool UsesNestedJavaDirectory(string argument)
        {
            return argument != null && argument.IndexOf("${natives_directory}/java", StringComparison.Ordinal) >= 0;
        }

        private static bool ShouldSkip(string markerPath, string current)
        {
            try
            {
                return File.Exists(markerPath)
                    && string.Equals(File.ReadAllText(markerPath).Trim(), current, StringComparison.Ordinal);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static List<string> ReadExcludes(Library lib)
        {
            var excludes = new List<string>();
            JNode excludeNode = JsonFields.Nav(JsonFields.Nav(lib.Json, "extract"), "exclude");
            if (excludeNode == null || excludeNode.Type != JNodeType.Array)
            {
                return excludes;
            }

            for (int i = 0; i < excludeNode.Count; i++)
            {
                JNode item = excludeNode.Get(i);
                if (item != null && item.Type == JNodeType.String)
                {
                    excludes.Add(item.AsString());
                }
            }

            return excludes;
        }

        private static bool HasExpectedNatives(GameRepo repo, VersionInfo info, string nativesDir)
        {
            try
            {
                for (int i = 0; i < info.Libraries.Count; i++)
                {
                    Library lib = info.Libraries[i];
                    if (!lib.IsNativeForCurrentPlatform)
                    {
                        continue;
                    }

                    RemoteFile artifact = lib.IsLegacyNative ? lib.NativeArtifact(repo.LibrariesDir) : lib.MainArtifact(repo.LibrariesDir);
                    if (artifact == null || !File.Exists(artifact.LocalPath))
                    {
                        return false;
                    }

                    List<string> excludes = ReadExcludes(lib);
                    using (var stream = new FileStream(artifact.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            string fileName = NativeFileName(entry, excludes);
                            if (fileName != null && !File.Exists(Path.Combine(nativesDir, fileName)))
                            {
                                return false;
                            }
                        }
                    }
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string NativeFileName(ZipArchiveEntry entry, List<string> excludes)
        {
            if (entry.Length == 0 && string.IsNullOrEmpty(entry.Name))
            {
                return null;
            }

            string name = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
            if (name.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) || IsExcluded(name, excludes))
            {
                return null;
            }

            string extension = Path.GetExtension(name).ToLowerInvariant();
            for (int i = 0; i < NativeExtensions.Length; i++)
            {
                if (extension == NativeExtensions[i])
                {
                    return Path.GetFileName(name);
                }
            }

            return null;
        }

        private static void Extract(string jarPath, string nativesDir, List<string> excludes)
        {
            using (var stream = new FileStream(jarPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                ZipSafety.ValidateArchive(zip, MaxEntries, MaxEntryBytes, MaxTotalBytes, MaxCompressionRatio);
                long totalBytes = 0;
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string fileName = NativeFileName(entry, excludes);
                    if (fileName == null)
                    {
                        continue;
                    }

                    string target = Path.Combine(nativesDir, fileName);
                    ZipSafety.ExtractToFileBounded(entry, target, MaxEntryBytes, ref totalBytes, MaxTotalBytes);
                }
            }
        }

        private static bool IsExcluded(string name, List<string> excludes)
        {
            if (name.StartsWith("META-INF", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            for (int i = 0; i < excludes.Count; i++)
            {
                if (name.StartsWith(excludes[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void TryDeleteDir(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
