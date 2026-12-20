using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;

namespace SampleWidgetPlugin
{
    public sealed class SampleWidgetPlugin : IL1WidgetPlugin
    {
        private static readonly IList<L1WidgetDefinition> Widgets = new List<L1WidgetDefinition>
        {
            new L1WidgetDefinition("sample-widget", "示例 L1 小组件", "由独立插件进程提供计数器状态与 RPC 行为。", "widgets"),
        }.AsReadOnly();

        private IPluginContext _context;
        private int _count;

        public Task InitializeAsync(IPluginContext context)
        {
            _context = context ?? throw new ArgumentNullException("context");
            string path = StatePath();
            _count = File.Exists(path) ? int.Parse(File.ReadAllText(path)) : 0;
            return Task.CompletedTask;
        }

        public Task<IList<L1WidgetDefinition>> GetWidgetsAsync()
        {
            return Task.FromResult(Widgets);
        }

        public Task<string> InvokeWidgetAsync(string widgetId, string method, string argumentsJson)
        {
            if (widgetId != "sample-widget")
            {
                throw new KeyNotFoundException("Widget was not found.");
            }

            switch (method)
            {
                case "ping":
                    return Task.FromResult("{\"status\":\"ok\"}");
                case "echo":
                    return Task.FromResult(argumentsJson);
                case "get":
                    return Task.FromResult("{\"count\":" + _count + "}");
                case "increment":
                    _count = checked(_count + 1);
                    Save();
                    return Task.FromResult("{\"count\":" + _count + "}");
                case "decrement":
                    _count = checked(_count - 1);
                    Save();
                    return Task.FromResult("{\"count\":" + _count + "}");
                case "reset":
                    _count = 0;
                    Save();
                    return Task.FromResult("{\"count\":0}");
                default:
                    throw new ArgumentException("Unknown widget method.", "method");
            }
        }

        private string StatePath()
        {
            return Path.Combine(_context.PluginDirectory, "state.json");
        }

        private void Save()
        {
            File.WriteAllText(StatePath(), _count.ToString());
        }

        public Task<string> InvokeAsync(string method, string argumentsJson)
        {
            if (method == "plugin.id")
            {
                return Task.FromResult("\"" + _context.PluginId + "\"");
            }

            throw new ArgumentException("Unknown plugin method.", "method");
        }

        public Task ShutdownAsync()
        {
            _context = null;
            return Task.CompletedTask;
        }
    }
}
