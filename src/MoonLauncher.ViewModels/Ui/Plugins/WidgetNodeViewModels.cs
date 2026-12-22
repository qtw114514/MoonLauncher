using System.Collections.ObjectModel;

namespace MoonLauncher.ViewModels.Ui.Plugins
{
    public abstract class WidgetNodeViewModel : ViewModelBase
    {
        private string _padding;

        public string Padding
        {
            get { return _padding; }
            set
            {
                if (_padding == value)
                {
                    return;
                }

                _padding = value;
                RaisePropertyChanged("Padding");
            }
        }
    }

    public sealed class WidgetBoxNodeViewModel : WidgetNodeViewModel
    {
        private WidgetNodeViewModel _child;
        private byte[] _backgroundImageBytes;
        private bool _hasBackgroundImage;
        private bool _showOverlay;
        private double _minHeight = 140;
        private double _maxHeight = 240;

        public double MinHeight
        {
            get { return _minHeight; }
            set
            {
                if (_minHeight == value)
                {
                    return;
                }

                _minHeight = value;
                RaisePropertyChanged("MinHeight");
            }
        }

        public double MaxHeight
        {
            get { return _maxHeight; }
            set
            {
                if (_maxHeight == value)
                {
                    return;
                }

                _maxHeight = value;
                RaisePropertyChanged("MaxHeight");
            }
        }

        public WidgetNodeViewModel Child
        {
            get { return _child; }
            set
            {
                if (ReferenceEquals(_child, value))
                {
                    return;
                }

                _child = value;
                RaisePropertyChanged("Child");
            }
        }

        public byte[] BackgroundImageBytes
        {
            get { return _backgroundImageBytes; }
            set
            {
                _backgroundImageBytes = value;
                HasBackgroundImage = value != null && value.Length > 0;
                RaisePropertyChanged("BackgroundImageBytes");
            }
        }

        public bool HasBackgroundImage
        {
            get { return _hasBackgroundImage; }
            set
            {
                if (_hasBackgroundImage == value)
                {
                    return;
                }

                _hasBackgroundImage = value;
                RaisePropertyChanged("HasBackgroundImage");
            }
        }

        public bool ShowOverlay
        {
            get { return _showOverlay; }
            set
            {
                if (_showOverlay == value)
                {
                    return;
                }

                _showOverlay = value;
                RaisePropertyChanged("ShowOverlay");
            }
        }
    }

    public sealed class WidgetStackNodeViewModel : WidgetNodeViewModel
    {
        public ObservableCollection<WidgetNodeViewModel> Children { get; private set; }

        public string Direction { get; set; }

        public double SpacingValue { get; set; }

        public WidgetStackNodeViewModel()
        {
            Children = new ObservableCollection<WidgetNodeViewModel>();
            Direction = "vertical";
            SpacingValue = 8;
        }
    }

    public sealed class WidgetTextNodeViewModel : WidgetNodeViewModel
    {
        public string Text { get; set; }

        public string Role { get; set; }

        public bool UseLightText { get; set; }

        public int MaxLines { get; set; }

        public double FontSize { get; set; }

        public bool IsBold { get; set; }
    }

    public sealed class WidgetButtonNodeViewModel : WidgetNodeViewModel
    {
        public string Label { get; set; }

        public string Style { get; set; }

        public RelayCommand ClickCommand { get; set; }
    }

    public sealed class WidgetCardViewModel : ViewModelBase
    {
        private string _position = "top-left";
        private double _width = double.NaN;
        private double _height = 220;
        private WidgetUiHostViewModel _host;
        private WidgetNodeViewModel _root;

        public string PluginId { get; set; }

        public string WidgetId { get; set; }

        public string Slot { get; set; }

        public string Title { get; set; }

        public string Description { get; set; }

        public WidgetNodeViewModel Root
        {
            get { return _root; }
            set
            {
                if (ReferenceEquals(_root, value))
                {
                    return;
                }

                _root = value;
                RaisePropertyChanged("Root");
            }
        }

        public string Position
        {
            get { return _position; }
            set
            {
                if (_position == value)
                {
                    return;
                }

                _position = value;
                RaisePropertyChanged("Position");
            }
        }

        public double Width
        {
            get { return _width; }
            set
            {
                if (_width.Equals(value))
                {
                    return;
                }

                _width = value;
                RaisePropertyChanged("Width");
            }
        }

        public double Height
        {
            get { return _height; }
            set
            {
                if (_height.Equals(value))
                {
                    return;
                }

                _height = value;
                RaisePropertyChanged("Height");
            }
        }

        public WidgetUiHostViewModel Host
        {
            get { return _host; }
            set
            {
                if (ReferenceEquals(_host, value))
                {
                    return;
                }

                _host = value;
                RaisePropertyChanged("Host");
            }
        }
    }

    public sealed class WidgetPageViewModel : ViewModelBase
    {
        private string _title;
        private WidgetNodeViewModel _root;

        public string Key { get; set; }

        public string Title
        {
            get { return _title; }
            set
            {
                if (_title == value)
                {
                    return;
                }

                _title = value;
                RaisePropertyChanged("Title");
            }
        }

        public WidgetNodeViewModel Root
        {
            get { return _root; }
            set
            {
                if (ReferenceEquals(_root, value))
                {
                    return;
                }

                _root = value;
                RaisePropertyChanged("Root");
            }
        }
    }

    public sealed class WidgetSettingsSectionViewModel
    {
        public string Key { get; set; }

        public string Title { get; set; }

        public WidgetNodeViewModel Root { get; set; }
    }
}
