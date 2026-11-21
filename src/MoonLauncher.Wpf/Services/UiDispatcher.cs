using System;
using System.Windows;
using System.Windows.Threading;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Wpf.Services
{
    public sealed class UiDispatcher : IUiDispatcher
    {
        private readonly Dispatcher _dispatcher;

        public UiDispatcher(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public bool IsUiThread
        {
            get { return _dispatcher.CheckAccess(); }
        }

        public void Post(Action action)
        {
            _dispatcher.BeginInvoke(action);
        }

        public void Send(Action action)
        {
            if (_dispatcher.CheckAccess())
            {
                action();
                return;
            }

            _dispatcher.Invoke(action);
        }
    }
}
