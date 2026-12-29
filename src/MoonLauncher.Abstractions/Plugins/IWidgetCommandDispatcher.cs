using System;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public interface IWidgetCommandDispatcher
    {
        void Register(string id, Func<Task> handler);

        Task DispatchAsync(string id);
    }
}
