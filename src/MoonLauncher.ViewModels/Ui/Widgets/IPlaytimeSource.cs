using System;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public interface IPlaytimeSource
    {
        Task<TimeSpan> GetPlaytimeAsync(string versionId, CancellationToken cancellationToken);
    }
}
