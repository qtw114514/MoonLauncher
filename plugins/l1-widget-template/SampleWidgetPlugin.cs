using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;

namespace SampleWidgetPlugin
{
    public sealed class SampleWidgetPlugin : IL1WidgetPlugin
    {
        private static readonly IList<L1WidgetDefinition> Widgets = new List<L1WidgetDefinition>
        {
            new L1WidgetDefinition("sample-widget", "示例 L1 小组件", "由独立插件进程提供行为。", "widgets"),
        }.AsReadOnly();

        private IPluginContext _context;

        public Task InitializeAsync(IPluginContext context)
        {
            _context = context ?? throw new ArgumentNullException("context");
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
                default:
                    throw new ArgumentException("Unknown widget method.", "method");
            }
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
