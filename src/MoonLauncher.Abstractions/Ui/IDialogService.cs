using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;

namespace MoonLauncher.Abstractions.Ui
{
    // 参数只用纯类型；取消确认时 ShowConfirmAsync 返回 false
    public interface IDialogService
    {
        Task ShowMessageAsync(string title, string message);

        Task<bool> ShowConfirmAsync(string title, string message);

        // 重试型错误弹窗：返回 true 表示用户点了「重试」，关闭为 false
        Task<bool> ShowRetryAsync(string title, string message, string retryText);

        Task ShowCrashAsync(CrashReport report);
    }
}
