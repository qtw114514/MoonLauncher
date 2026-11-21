using System;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels
{
    // 词条不缓存到字段；L.Changed 后由子类重 raise 各标签属性
    public abstract class LocalizedViewModelBase : ViewModelBase
    {
        private readonly IUiDispatcher _dispatcher;

        protected LocalizedViewModelBase(IUiDispatcher dispatcher)
        {
            if (dispatcher == null)
            {
                throw new ArgumentNullException("dispatcher");
            }

            _dispatcher = dispatcher;
            L.Changed += OnCultureChanged;
        }

        protected abstract void RefreshLocalized();

        protected void RunOnUi(Action action)
        {
            if (action == null)
            {
                return;
            }

            if (_dispatcher.IsUiThread)
            {
                action();
            }
            else
            {
                _dispatcher.Post(action);
            }
        }

        private void OnCultureChanged()
        {
            if (_dispatcher.IsUiThread)
            {
                RefreshLocalized();
            }
            else
            {
                _dispatcher.Send(RefreshLocalized);
            }
        }
    }
}
