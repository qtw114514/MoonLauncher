using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;

namespace MoonLauncher.Abstractions.Ui
{
    // 参数只用纯类型；取消确认时 ShowConfirmAsync 返回 false
    public interface IDialogService
    {
        Task ShowMessageAsync(string title, string message);

        Task<bool> ShowConfirmAsync(string title, string message);

        Task ShowCrashAsync(CrashReport report);
    }
}
