using System;

namespace MoonLauncher.Abstractions.Ui
{
    // VM 侧导航契约；页面实现由各自 UI 项目注册，VM 只持有 pageKey
    public interface INavigationService
    {
        event Action CurrentPageChanged;

        string CurrentPageKey { get; }

        bool CanGoBack { get; }

        void NavigateTo(string pageKey);

        void Back();
    }
}
