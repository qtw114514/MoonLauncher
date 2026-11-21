namespace MoonLauncher.Abstractions.Ui
{
    // 窗口内横幅提示；不打断当前操作
    public interface INotificationService
    {
        void Show(string title, string message);
    }
}
