using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.ViewModels.Ui.More
{
    public interface IUpdateFacade
    {
        Task<UpdateCheckResult> CheckForUpdateAsync();

        // 返回 true 表示更新助手已启动、应用即将退出；进度取 0.0–1.0，可为 null
        Task<bool> DownloadAndApplyAsync(UpdateCheckResult result, IProgress<double> progress, CancellationToken cancellationToken);
    }
}
