using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class WidgetRowViewModel : ViewModelBase
    {
        public WidgetRowViewModel(InstalledWidget widget)
        {
            PluginId = widget.PluginId;
            WidgetId = widget.WidgetId;
            Title = widget.Title;
            Description = widget.Description;
            Version = widget.Version;
            IsEnabled = widget.IsEnabled;
        }

        public string PluginId { get; private set; }

        public string WidgetId { get; private set; }

        public string Title { get; private set; }

        public string Description { get; private set; }

        public string Version { get; private set; }

        public bool IsEnabled { get; private set; }
    }
}
