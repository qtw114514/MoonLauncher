using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Http
{
    public sealed class DownloadOptions
    {
        // 暂停门：每次请求前与复制循环每个缓冲前同步调用，可为 null
        public Action Checkpoint { get; set; }

        // 返回每秒字节数，0 表示不限速，可为 null
        public Func<int> SpeedLimitBytesPerSecond { get; set; }

        // 镜像展开钩子（第 2 步用）；对 Urls 里每个地址逐个调用，结果合并去重；null 时直接用 DownloadItem.Urls
        public Func<string, IList<string>> CandidateExpander { get; set; }

        // 断网等待钩子（第 3 步 NetWatch 用）；null 时断网类异常直接抛出
        public Func<Exception, CancellationToken, Task> OfflineWait { get; set; }
    }
}
