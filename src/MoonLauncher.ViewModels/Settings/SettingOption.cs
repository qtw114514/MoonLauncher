using System;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed class SettingOption : ViewModelBase
    {
        private readonly Func<string> _label;
        private bool _isSelected;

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

        public bool IsSelected
        {
            get { return _isSelected; }
            internal set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                RaisePropertyChanged("IsSelected");
            }
        }

        public void RefreshLabel()
        {
            RaisePropertyChanged("Label");
        }
    }
}
