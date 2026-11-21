using System.Threading.Tasks;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.ViewModels.Ui.More
{
    public interface IUpdateFacade
    {
        Task<UpdateCheckResult> CheckForUpdateAsync();
    }
}
