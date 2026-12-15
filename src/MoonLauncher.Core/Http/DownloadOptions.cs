using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Http
{
    public sealed class DownloadOptions
    {
        public Action Checkpoint { get; set; }

        public Func<int> SpeedLimitBytesPerSecond { get; set; }

        public Func<string, IList<string>> CandidateExpander { get; set; }

        public Func<Exception, CancellationToken, Task> OfflineWait { get; set; }

        public Action<bool> OnOfflineWaitChanged { get; set; }

        public bool VerifyExistingContent { get; set; } = true;

        public TimeSpan ReconnectStallLimit { get; set; } = TimeSpan.FromMinutes(10);
    }
}
