using System;

namespace MoonLauncher.Abstractions.Ui
{
    public interface IUiDispatcher
    {
        bool IsUiThread { get; }

        void Post(Action action);

        void Send(Action action);
    }
}
