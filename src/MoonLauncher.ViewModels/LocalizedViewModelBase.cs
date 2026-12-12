using System;
using System.Threading.Tasks;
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

        protected Task RunOnUiAsync(Action action)
        {
            if (action == null)
            {
                return Task.CompletedTask;
            }

            if (_dispatcher.IsUiThread)
            {
                action();
                return Task.CompletedTask;
            }

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _dispatcher.Post(() =>
            {
                try
                {
                    action();
                    tcs.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });
            return tcs.Task;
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
