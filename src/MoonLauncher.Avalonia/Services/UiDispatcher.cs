using System;
using Avalonia.Threading;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class UiDispatcher : IUiDispatcher
    {
        public bool IsUiThread
        {
            get { return Dispatcher.UIThread.CheckAccess(); }
        }

        public void Post(Action action)
        {
            Dispatcher.UIThread.Post(action);
        }

        public void Send(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                action();
                return;
            }

            Dispatcher.UIThread.Invoke(action);
        }
    }
}
