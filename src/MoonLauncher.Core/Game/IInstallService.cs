using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Game
{
    public sealed class InstallProgressInfo
    {
        public string Stage { get; set; }

        public double Ratio { get; set; }

        public double SpeedBytesPerSecond { get; set; }

        public long ReceivedBytes { get; set; } = -1;

        public long TotalBytes { get; set; } = -1;

        public string SourceName { get; set; }
    }

    public interface IInstallService
    {
        // checkpoint 是任务层暂停门，下载循环在每个缓冲前调用；null 表示不暂停
        // 返回新建实例的 id：原版等于 mcVersion，加载器版本由安装器按 mc+loader 版本决定
        Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null);

        Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken);

        // 把对应 MC 版本的 Fabric API mod 下载进 versionId 实例的 mods 目录；versionId 是 InstallAsync 的返回值
        Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken);

        Task DeleteVersionAsync(string versionId);
    }
}
