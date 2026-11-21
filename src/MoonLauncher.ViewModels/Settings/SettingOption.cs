using System;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed class SettingOption : ViewModelBase
    {
        private readonly Func<string> _label;

        public SettingOption(string value, Func<string> label)
        {
            Value = value;
            _label = label;
        }

        public string Value { get; private set; }

        public string Label
        {
            get { return _label(); }
        }

        public void RefreshLabel()
        {
            RaisePropertyChanged("Label");
        }
    }
}
