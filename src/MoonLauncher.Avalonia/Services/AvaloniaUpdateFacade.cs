using System.Threading.Tasks;
using MoonLauncher.Core.Updates;
using MoonLauncher.ViewModels.Ui.More;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class AvaloniaUpdateFacade : IUpdateFacade
    {
        public Task<UpdateCheckResult> CheckForUpdateAsync()
        {
            return Task.FromResult<UpdateCheckResult>(null);
        }
    }
}
