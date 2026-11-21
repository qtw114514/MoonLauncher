using System.Collections.Generic;

namespace MoonLauncher.Core.Ui.Maintenance
{
    public sealed class CacheCleanupResult
    {
        public CacheCleanupResult()
        {
            Failures = new List<string>();
        }

        public int DeletedFileCount { get; set; }

        public int DeletedDirectoryCount { get; set; }

        public long FreedBytes { get; set; }

        public IList<string> Failures { get; private set; }
    }
}
