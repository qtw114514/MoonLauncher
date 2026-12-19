using System;
using System.Threading;
using MoonLauncher.Abstractions.Ui;
using Terminal.Gui;

namespace MoonLauncher.Tui.Services
{
    public sealed class UiDispatcher : IUiDispatcher
    {
        private readonly int _uiThreadId;

        public UiDispatcher()
        {
            _uiThreadId = Environment.CurrentManagedThreadId;
        }

        public bool IsUiThread
        {
            get { return Environment.CurrentManagedThreadId == _uiThreadId; }
        }

        public void Post(Action action)
        {
            if (action == null)
            {
                return;
            }

            if (Application.Initialized)
            {
                Application.Invoke(action);
            }
            else if (IsUiThread)
            {
                action();
            }
        }

        public void Send(Action action)
        {
            if (action == null)
            {
                return;
            }

            if (IsUiThread)
            {
                action();
                return;
            }

            if (!Application.Initialized)
            {
                action();
                return;
            }

            using var completed = new ManualResetEventSlim(false);
            Exception captured = null;
            Application.Invoke(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    completed.Set();
                }
            });
            completed.Wait();
            if (captured != null)
            {
                throw captured;
            }
        }
    }
}
