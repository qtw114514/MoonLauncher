using System.Collections.Generic;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class WidgetRowViewModel : ViewModelBase
    {
        private string _stateText;
        private bool _isEnabled;

        public WidgetRowViewModel(InstalledWidget widget, bool hasExecutableEntry = false)
        {
            PluginId = widget.PluginId;
            WidgetId = widget.WidgetId;
            Title = widget.Title;
            Description = widget.Description;
            Version = widget.Version;
            IsEnabled = widget.IsEnabled;
            Kind = widget.Kind;
            Permissions = widget.Permissions;
            HasExecutableEntry = hasExecutableEntry;
        }

        public string PluginId { get; private set; }

        public string WidgetId { get; private set; }

        public string Title { get; private set; }

        public string Description { get; private set; }

        public string Version { get; private set; }

        public bool IsEnabled
        {
            get { return _isEnabled; }
            private set
            {
                if (_isEnabled == value)
                {
                    return;
                }

                _isEnabled = value;
                RaisePropertyChanged("IsEnabled");
                RaisePropertyChanged("CanRun");
            }
        }

        public string Kind { get; private set; }

        public IList<string> Permissions { get; private set; }

        public bool HasExecutableEntry { get; private set; }

        public bool CanRun
        {
            get { return Kind == "l1" && IsEnabled && HasExecutableEntry; }
        }

        public string PermissionText
        {
            get { return Permissions.Count == 0 ? L.Widgets.NoPermissions : string.Join(", ", Permissions); }
        }

        public string StateText
        {
            get { return _stateText; }
            set { _stateText = value; RaisePropertyChanged("StateText"); }
        }
    }
}
