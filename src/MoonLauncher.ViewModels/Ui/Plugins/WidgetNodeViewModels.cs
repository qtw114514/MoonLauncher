using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Plugins;

namespace MoonLauncher.ViewModels.Ui.Plugins
{
    public abstract class WidgetNodeViewModel : ViewModelBase
    {
        private string _padding = "none";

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

    public sealed class WidgetEffectViewModel : ViewModelBase
    {
        private bool _hasBackdrop;
        private double _blurRadius;
        private byte[] _normalMapRgba;
        private int _normalMapWidth;
        private int _normalMapHeight;
        private double _displaceStrength;
        private double _chromaticOffset;
        private double _lightX = 0.25;
        private double _lightY = 0.15;
        private double _specularIntensity;
        private double _specularSharpness = 3.0;
        private string _tintColor = "#FFFFFFFF";
        private double _tintOpacity;
        private double _noiseStrength;
        private int _revision;

        public bool HasBackdrop
        {
            get { return _hasBackdrop; }
            set { _hasBackdrop = value; RaisePropertyChanged("HasBackdrop"); }
        }

        public double BlurRadius
        {
            get { return _blurRadius; }
            set { _blurRadius = value; RaisePropertyChanged("BlurRadius"); }
        }

        public byte[] NormalMapRgba
        {
            get { return _normalMapRgba; }
            set { _normalMapRgba = value; RaisePropertyChanged("NormalMapRgba"); RaisePropertyChanged("HasNormalMap"); }
        }

        public int NormalMapWidth
        {
            get { return _normalMapWidth; }
            set { _normalMapWidth = value; RaisePropertyChanged("NormalMapWidth"); }
        }

        public int NormalMapHeight
        {
            get { return _normalMapHeight; }
            set { _normalMapHeight = value; RaisePropertyChanged("NormalMapHeight"); }
        }

        public bool HasNormalMap
        {
            get { return _normalMapRgba != null && _normalMapRgba.Length > 0 && _normalMapWidth > 0 && _normalMapHeight > 0; }
        }

        public double DisplaceStrength
        {
            get { return _displaceStrength; }
            set { _displaceStrength = value; RaisePropertyChanged("DisplaceStrength"); }
        }

        public double ChromaticOffset
        {
            get { return _chromaticOffset; }
            set { _chromaticOffset = value; RaisePropertyChanged("ChromaticOffset"); }
        }

        public double LightX
        {
            get { return _lightX; }
            set { _lightX = value; RaisePropertyChanged("LightX"); }
        }

        public double LightY
        {
            get { return _lightY; }
            set { _lightY = value; RaisePropertyChanged("LightY"); }
        }

        public double SpecularIntensity
        {
            get { return _specularIntensity; }
            set { _specularIntensity = value; RaisePropertyChanged("SpecularIntensity"); }
        }

        public double SpecularSharpness
        {
            get { return _specularSharpness; }
            set { _specularSharpness = value; RaisePropertyChanged("SpecularSharpness"); }
        }

        public string TintColor
        {
            get { return _tintColor; }
            set { _tintColor = value; RaisePropertyChanged("TintColor"); }
        }

        public double TintOpacity
        {
            get { return _tintOpacity; }
            set { _tintOpacity = value; RaisePropertyChanged("TintOpacity"); }
        }

        public double NoiseStrength
        {
            get { return _noiseStrength; }
            set { _noiseStrength = value; RaisePropertyChanged("NoiseStrength"); }
        }

        public int Revision
        {
            get { return _revision; }
            set { _revision = value; RaisePropertyChanged("Revision"); }
        }

        public static WidgetEffectViewModel FromDefinition(
            WidgetEffectGraphDefinition graph,
            IDictionary<string, WidgetNormalMapAsset> assets)
        {
            if (graph == null || graph.Nodes == null || graph.Nodes.Count == 0)
            {
                return null;
            }

            var vm = new WidgetEffectViewModel();
            for (int i = 0; i < graph.Nodes.Count; i++)
            {
                WidgetEffectNodeDefinition node = graph.Nodes[i];
                if (node == null)
                {
                    continue;
                }

                switch (node.Type)
                {
                    case "backdrop":
                        vm.HasBackdrop = true;
                        break;
                    case "blur":
                        vm.BlurRadius = node.Radius;
                        break;
                    case "displace":
                        vm.DisplaceStrength = node.Strength;
                        WidgetNormalMapAsset asset;
                        if (assets != null && !string.IsNullOrEmpty(node.NormalMap) && assets.TryGetValue(node.NormalMap, out asset))
                        {
                            vm.NormalMapRgba = asset.RgbaBytes;
                            vm.NormalMapWidth = asset.Width;
                            vm.NormalMapHeight = asset.Height;
                        }

                        break;
                    case "chromaticAberration":
                        vm.ChromaticOffset = node.Offset;
                        break;
                    case "specularRim":
                        vm.LightX = node.LightX;
                        vm.LightY = node.LightY;
                        vm.SpecularIntensity = node.Intensity;
                        vm.SpecularSharpness = node.Sharpness;
                        break;
                    case "tint":
                        vm.TintColor = node.Color;
                        vm.TintOpacity = node.Opacity;
                        break;
                    case "noise":
                        vm.NoiseStrength = node.Strength;
                        break;
                }
            }

            vm.Revision = 1;
            return vm;
        }
    }

    public sealed class WidgetBoxNodeViewModel : WidgetNodeViewModel
    {
        private WidgetNodeViewModel _child;
        private byte[] _backgroundImageBytes;
        private bool _hasBackgroundImage;
        private bool _showOverlay;
        private WidgetEffectViewModel _effect;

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

        public WidgetEffectViewModel Effect
        {
            get { return _effect; }
            set
            {
                if (ReferenceEquals(_effect, value))
                {
                    return;
                }

                _effect = value;
                RaisePropertyChanged("Effect");
                RaisePropertyChanged("HasEffect");
            }
        }

        public bool HasEffect
        {
            get { return _effect != null; }
        }
    }

    public sealed class WidgetStackNodeViewModel : WidgetNodeViewModel
    {
        public WidgetStackNodeViewModel()
        {
            Children = new ObservableCollection<WidgetNodeViewModel>();
            Direction = "vertical";
            Spacing = "sm";
            SpacingValue = ThemeTokens.SpacingItem;
        }

        public ObservableCollection<WidgetNodeViewModel> Children { get; private set; }

        public string Direction { get; set; }

        public string Spacing { get; set; }

        public double SpacingValue { get; set; }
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

    public sealed class WidgetImageNodeViewModel : WidgetNodeViewModel
    {
        private byte[] _imageBytes;
        private bool _hasImage;

        public byte[] ImageBytes
        {
            get { return _imageBytes; }
            set
            {
                _imageBytes = value;
                HasImage = value != null && value.Length > 0;
                RaisePropertyChanged("ImageBytes");
            }
        }

        public bool HasImage
        {
            get { return _hasImage; }
            set
            {
                if (_hasImage == value)
                {
                    return;
                }

                _hasImage = value;
                RaisePropertyChanged("HasImage");
            }
        }

        public string HeightKey { get; set; }

        public double HeightValue { get; set; }

        public string Alt { get; set; }

        public bool HasAlt
        {
            get { return !string.IsNullOrEmpty(Alt); }
        }
    }

    public sealed class WidgetButtonNodeViewModel : WidgetNodeViewModel
    {
        public string Label { get; set; }

        public string Style { get; set; }

        public bool IsPrimary
        {
            get { return string.Equals(Style, "primary", System.StringComparison.Ordinal); }
        }

        public RelayCommand ClickCommand { get; set; }
    }

    public sealed class WidgetBadgeNodeViewModel : WidgetNodeViewModel
    {
        public string Content { get; set; }

        public string Tone { get; set; }

        public bool IsAccent
        {
            get { return string.Equals(Tone, "accent", System.StringComparison.Ordinal); }
        }
    }

    public sealed class WidgetListNodeViewModel : WidgetNodeViewModel
    {
        public WidgetListNodeViewModel()
        {
            Items = new ObservableCollection<WidgetNodeViewModel>();
        }

        public ObservableCollection<WidgetNodeViewModel> Items { get; private set; }
    }

    public sealed class WidgetCardViewModel : ViewModelBase
    {
        private WidgetNodeViewModel _root;
        private bool _isRefreshing;
        private string _title;
        private string _description;
        private string _size = "md";
        private int _columnSpan = 2;
        private int _rowSpan = 1;
        private bool _canMoveEarlier;
        private bool _canMoveLater;
        private IList<string> _supportedSizes = new List<string> { "md" };

        public string PluginId { get; set; }

        public string WidgetId { get; set; }

        public string Key
        {
            get { return HomeWidgetLayoutStore.MakeKey(PluginId, WidgetId); }
        }

        public string Slot { get; set; }

        public string DefaultSize { get; set; }

        public string Size
        {
            get { return _size; }
            set
            {
                if (string.Equals(_size, value, StringComparison.Ordinal))
                {
                    return;
                }

                _size = value;
                RaisePropertyChanged("Size");
                RaisePropertyChanged("IsSmall");
                RaisePropertyChanged("IsMedium");
                RaisePropertyChanged("IsLarge");
            }
        }

        public int ColumnSpan
        {
            get { return _columnSpan; }
            set
            {
                if (_columnSpan == value)
                {
                    return;
                }

                _columnSpan = value;
                RaisePropertyChanged("ColumnSpan");
            }
        }

        public int RowSpan
        {
            get { return _rowSpan; }
            set
            {
                if (_rowSpan == value)
                {
                    return;
                }

                _rowSpan = value;
                RaisePropertyChanged("RowSpan");
            }
        }

        public IList<string> SupportedSizes
        {
            get { return _supportedSizes; }
            set
            {
                _supportedSizes = value ?? new List<string>();
                RaisePropertyChanged("SupportedSizes");
                RaisePropertyChanged("CanResize");
                RaisePropertyChanged("SupportsSmall");
                RaisePropertyChanged("SupportsMedium");
                RaisePropertyChanged("SupportsLarge");
            }
        }

        public bool CanResize
        {
            get { return _supportedSizes != null && _supportedSizes.Count > 1; }
        }

        public bool SupportsSmall
        {
            get { return SupportsSize("sm"); }
        }

        public bool SupportsMedium
        {
            get { return SupportsSize("md"); }
        }

        public bool SupportsLarge
        {
            get { return SupportsSize("lg"); }
        }

        public bool IsSmall
        {
            get { return string.Equals(_size, "sm", StringComparison.Ordinal); }
        }

        public bool IsMedium
        {
            get { return string.Equals(_size, "md", StringComparison.Ordinal); }
        }

        public bool IsLarge
        {
            get { return string.Equals(_size, "lg", StringComparison.Ordinal); }
        }

        public string Title
        {
            get { return _title; }
            set
            {
                if (string.Equals(_title, value, StringComparison.Ordinal))
                {
                    return;
                }

                _title = value;
                RaisePropertyChanged("Title");
            }
        }

        public string Description
        {
            get { return _description; }
            set
            {
                if (string.Equals(_description, value, StringComparison.Ordinal))
                {
                    return;
                }

                _description = value;
                RaisePropertyChanged("Description");
            }
        }

        public string RefreshLabel { get { return L.Widgets.Refresh; } }

        public string MoveEarlierLabel { get { return L.Widgets.MoveEarlier; } }

        public string MoveLaterLabel { get { return L.Widgets.MoveLater; } }

        public string ResizeMenuLabel { get { return L.Widgets.Resize; } }

        public string SizeSmallLabel { get { return L.Widgets.SizeSmall; } }

        public string SizeMediumLabel { get { return L.Widgets.SizeMedium; } }

        public string SizeLargeLabel { get { return L.Widgets.SizeLarge; } }

        public string HideLabel { get { return L.Widgets.HideFromHome; } }

        public string ResetLayoutLabel { get { return L.Widgets.ResetLayout; } }

        public bool HasRefreshAction { get; set; }

        public bool CanMoveEarlier
        {
            get { return _canMoveEarlier; }
            set
            {
                if (_canMoveEarlier == value)
                {
                    return;
                }

                _canMoveEarlier = value;
                RaisePropertyChanged("CanMoveEarlier");
                if (MoveEarlierCommand != null)
                {
                    MoveEarlierCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public bool CanMoveLater
        {
            get { return _canMoveLater; }
            set
            {
                if (_canMoveLater == value)
                {
                    return;
                }

                _canMoveLater = value;
                RaisePropertyChanged("CanMoveLater");
                if (MoveLaterCommand != null)
                {
                    MoveLaterCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public AsyncRelayCommand RefreshCommand { get; set; }

        public RelayCommand MoveEarlierCommand { get; set; }

        public RelayCommand MoveLaterCommand { get; set; }

        public RelayCommand SetSmallCommand { get; set; }

        public RelayCommand SetMediumCommand { get; set; }

        public RelayCommand SetLargeCommand { get; set; }

        public RelayCommand CycleSizeCommand { get; set; }

        public AsyncRelayCommand HideCommand { get; set; }

        public RelayCommand ResetLayoutCommand { get; set; }

        public bool IsRefreshing
        {
            get { return _isRefreshing; }
            set
            {
                if (_isRefreshing == value)
                {
                    return;
                }

                _isRefreshing = value;
                RaisePropertyChanged("IsRefreshing");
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

        public bool SupportsSize(string size)
        {
            if (_supportedSizes == null || string.IsNullOrEmpty(size))
            {
                return false;
            }

            for (int i = 0; i < _supportedSizes.Count; i++)
            {
                if (string.Equals(_supportedSizes[i], size, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public void ApplySize(string size)
        {
            Size = size;
            ColumnSpan = WidgetGridLayout.ColumnSpanForSize(size);
            RowSpan = WidgetGridLayout.RowSpanForSize(size);
        }

        public void NotifyLocalizedLabelsChanged()
        {
            RaisePropertyChanged("RefreshLabel");
            RaisePropertyChanged("MoveEarlierLabel");
            RaisePropertyChanged("MoveLaterLabel");
            RaisePropertyChanged("ResizeMenuLabel");
            RaisePropertyChanged("SizeSmallLabel");
            RaisePropertyChanged("SizeMediumLabel");
            RaisePropertyChanged("SizeLargeLabel");
            RaisePropertyChanged("HideLabel");
            RaisePropertyChanged("ResetLayoutLabel");
        }
    }
}
