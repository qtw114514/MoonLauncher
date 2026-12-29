using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.Plugins.L0
{
    public sealed class L0CommandDispatcher : IWidgetCommandDispatcher
    {
        private readonly Dictionary<string, Func<Task>> _actions = new Dictionary<string, Func<Task>>(StringComparer.Ordinal);

        public void Register(string id, Func<Task> handler)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentNullException("id");
            }

            if (handler == null)
            {
                throw new ArgumentNullException("handler");
            }

            _actions[id] = handler;
        }

        public Task DispatchAsync(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentNullException("id");
            }

            Func<Task> handler;
            if (!_actions.TryGetValue(id, out handler))
            {
                throw new InvalidOperationException("L0 command action is not registered: " + id);
            }

            return handler();
        }
    }
}
