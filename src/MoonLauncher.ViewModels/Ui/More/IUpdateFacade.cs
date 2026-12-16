using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.ViewModels.Ui.More
{
    public interface IUpdateFacade
    {
        UpdateCheckResult LatestResult { get; }
        event Action<UpdateCheckResult> CheckCompleted;
        Task<UpdateCheckResult> CheckForUpdateAsync();
        Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken);
        Task<bool> DownloadAndApplyAsync(UpdateCheckResult result, IProgress<double> progress, CancellationToken cancellationToken);
    }
}
