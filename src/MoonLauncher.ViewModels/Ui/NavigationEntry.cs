using System;

namespace MoonLauncher.ViewModels.Ui
{
    // 左侧导航项；标签经 Func 现场取词条，语言切换后自动更新
    public sealed class NavigationEntry : ViewModelBase
    {
        private readonly Func<string> _label;
        private readonly Action<string> _onSelected;
        private bool _isSelected;

        public NavigationEntry(string key, Func<string> label, Action<string> onSelected)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentNullException("key");
            }

            if (label == null)
            {
                throw new ArgumentNullException("label");
            }

            if (onSelected == null)
            {
                throw new ArgumentNullException("onSelected");
            }

            Key = key;
            _label = label;
            _onSelected = onSelected;
        }

        public string Key { get; private set; }

        public string Label
        {
            get { return _label(); }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                RaisePropertyChanged("IsSelected");
                if (value)
                {
                    _onSelected(Key);
                }
            }
        }

        // 语言切换后由持有方通知标签刷新
        internal void RefreshLabel()
        {
            RaisePropertyChanged("Label");
        }

        // 导航驱动选中态时不回叫，避免循环导航
        internal void SyncSelected(bool value)
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            RaisePropertyChanged("IsSelected");
        }
    }
}
