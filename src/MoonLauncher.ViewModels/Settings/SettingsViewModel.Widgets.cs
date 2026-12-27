using System;
using MoonLauncher.ViewModels.Ui.Widgets;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private WidgetsViewModel _widgetList;

        public WidgetsViewModel WidgetList
        {
            get { return _widgetList; }
            set
            {
                if (!ReferenceEquals(_widgetList, value))
                {
                    _widgetList = value;
                    RaisePropertyChanged("WidgetList");
                }
            }
        }
    }
}
