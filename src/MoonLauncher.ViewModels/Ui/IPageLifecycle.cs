namespace MoonLauncher.ViewModels.Ui
{
    // 需要感知进入/离开二级页的 VM（如版本设置页在离开时 SaveNow 并释放 InstanceSettingsStore）
    public interface IPageLifecycle
    {
        void OnNavigatedTo();

        void OnNavigatedFrom();
    }
}
