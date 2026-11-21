using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Plugins.Manifests;

namespace MoonLauncher.Plugins.L0
{
    public sealed class L0CommandDispatcher
    {
        private readonly Dictionary<string, Func<Task>> _actions = new Dictionary<string, Func<Task>>(StringComparer.Ordinal);

        public void Register(string action, Func<Task> handler)
        {
            if (action == null || handler == null)
            {
                throw new ArgumentNullException(action == null ? "action" : "handler");
            }

            _actions.Add(action, handler);
        }

        public Task DispatchAsync(L0CommandPrimitive command)
        {
            if (command == null)
            {
                throw new ArgumentNullException("command");
            }

            Func<Task> handler;
            if (!_actions.TryGetValue(command.Action, out handler))
            {
                throw new InvalidOperationException("L0 command action is not registered: " + command.Action);
            }

            return handler();
        }
    }
}
