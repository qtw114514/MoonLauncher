using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Http
{
    public sealed class DownloadItem
    {
        public DownloadItem()
        {
            Urls = new List<string>();
            Size = -1;
            UseMirror = true;
        }

        public IList<string> Urls { get; private set; }

        public string LocalPath { get; set; }

        public string Sha1 { get; set; }

        public string Sha512 { get; set; }

        public long Size { get; set; }

        public bool UseMirror { get; set; }

        public bool IsValid(bool quick)
        {
            return IsValid(quick, true);
        }

        public bool IsValid(bool quick, bool verifyExistingContent)
        {
            return MatchesFile(LocalPath, quick, verifyExistingContent);
        }

        internal bool MatchesFile(string path, bool quick)
        {
            return MatchesFile(path, quick, true);
        }

        internal bool MatchesFile(string path, bool quick, bool verifyExistingContent)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    return false;
                }

                long length = new FileInfo(path).Length;
                if (Size >= 0 && length != Size)
                {
                    return false;
                }

                if (length == 0 && Size != 0)
                {
                    return false;
                }

                bool hasHash = !string.IsNullOrEmpty(Sha1) || !string.IsNullOrEmpty(Sha512);
                if (quick && (!verifyExistingContent || !hasHash))
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(Sha1)
                    && !string.Equals(FileHash.Sha1File(path), Sha1, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (!string.IsNullOrEmpty(Sha512)
                    && !string.Equals(FileHash.Sha512File(path), Sha512, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
