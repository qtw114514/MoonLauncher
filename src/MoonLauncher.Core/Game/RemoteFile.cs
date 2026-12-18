using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    public sealed class RemoteFile
    {
        public IList<string> Urls { get; internal set; }
        public string LocalPath { get; internal set; }
        public string Sha1 { get; internal set; }
        public long Size { get; internal set; }

        internal static RemoteFile Create(string localPath, string sha1, long size, IList<string> urls)
        {
            return new RemoteFile
            {
                LocalPath = localPath,
                Sha1 = sha1,
                Size = size,
                Urls = urls ?? new List<string>(),
            };
        }

        internal static string CombineLibrariesPath(string librariesDir, string mavenRelativePath)
        {
            return CombineWithinRoot(librariesDir, mavenRelativePath, "library");
        }

        internal static string CombineWithinRoot(string rootDir, string relativePath, string label)
        {
            if (string.IsNullOrWhiteSpace(rootDir))
            {
                throw new ArgumentNullException("rootDir");
            }

            if (string.IsNullOrWhiteSpace(relativePath))
            {
                throw new InvalidDataException("Empty " + label + " path.");
            }

            string normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(normalized))
            {
                throw new InvalidDataException("Rooted " + label + " path: " + relativePath);
            }

            string fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullTarget = Path.GetFullPath(Path.Combine(fullRoot, normalized));
            if (!fullTarget.StartsWith(fullRoot + Path.DirectorySeparatorChar, PlatformInfo.PathComparison))
            {
                throw new InvalidDataException("Unsafe " + label + " path: " + relativePath);
            }

            return fullTarget;
        }
    }
}
