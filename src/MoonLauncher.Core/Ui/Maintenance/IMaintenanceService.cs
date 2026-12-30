using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;

namespace MoonLauncher.Core.Ui.Maintenance
{
    public interface IMaintenanceService
    {
        string DataDirectory { get; }

        Task<string> ReadLauncherLogAsync();

        Task<string> ReadLatestGameLogAsync();

        IList<string> ListCrashReports();

        Task<CrashReport> AnalyzeCrashAsync(string filePath);

        Task<CacheCleanupResult> CleanCacheAsync();

        Task<IList<SourceConnectivityResult>> TestSourcesAsync();
    }
}
