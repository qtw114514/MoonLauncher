using System;
using System.Collections.Generic;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class LoaderCardViewModel : ViewModelBase
    {
        private readonly Func<string> _label;
        private readonly Func<string> _description;
        private bool _isSelected;
        private bool _isExpanded;
        private bool _isAvailable = true;
        private bool _isFailed;
        private bool _withFabricApi = true;
        private bool _withQsl = true;
        private bool _withOptiFine;
        private bool _withLiteLoader;

        internal LoaderCardViewModel(VersionLoader loader, Func<string> label, Func<string> description)
        {
            Loader = loader;
            _label = label;
            _description = description;
        }

        public VersionLoader Loader { get; private set; }

        public string Label
        {
            get { return _label(); }
        }

        public string Description
        {
            get { return _description(); }
        }

        public string AddOnHint
        {
            get
            {
                switch (Loader)
                {
                    case VersionLoader.Vanilla:
                    case VersionLoader.LiteLoader:
                        return "OptiFine";
                    case VersionLoader.OptiFine:
                        return string.Empty;
                    case VersionLoader.Fabric:
                        return "Fabric API · OptiFine";
                    case VersionLoader.Forge:
                        return "OptiFine · LiteLoader";
                    case VersionLoader.Quilt:
                        return "QSL · OptiFine";
                    default:
                        return string.Empty;
                }
            }
        }

        public string IconKey
        {
            get { return LoaderIcons.KeyFor(Loader); }
        }

        public bool IsMainLoader
        {
            get { return Loader != VersionLoader.OptiFine; }
        }

        public bool IsAddOnRow
        {
            get { return Loader == VersionLoader.OptiFine; }
        }

        private string _rowValueText = string.Empty;
        private bool _hasRowValue;

        public string RowValueText
        {
            get { return _rowValueText; }
            internal set { Set(ref _rowValueText, value, "RowValueText"); }
        }

        public bool HasRowValue
        {
            get { return _hasRowValue; }
            internal set { Set(ref _hasRowValue, value, "HasRowValue"); }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            internal set { Set(ref _isSelected, value, "IsSelected"); }
        }

        private bool _canClear;

        public bool CanClear
        {
            get { return _canClear; }
            internal set { Set(ref _canClear, value, "CanClear"); }
        }

        private bool _canUndo;

        public bool CanUndo
        {
            get { return _canUndo; }
            internal set { Set(ref _canUndo, value, "CanUndo"); }
        }

        public bool IsExpanded
        {
            get { return _isExpanded; }
            internal set { Set(ref _isExpanded, value, "IsExpanded"); }
        }

        public bool IsAvailable
        {
            get { return _isAvailable; }
            internal set { Set(ref _isAvailable, value, "IsAvailable"); }
        }

        public bool IsFailed
        {
            get { return _isFailed; }
            internal set { Set(ref _isFailed, value, "IsFailed"); }
        }

        private string _failureMessage;

        public string FailureMessage
        {
            get { return _failureMessage; }
            internal set
            {
                if (Set(ref _failureMessage, value, "FailureMessage"))
                {
                    RaisePropertyChanged("HasFailureMessage");
                    RaisePropertyChanged("FailureDisplayText");
                }
            }
        }

        public bool HasFailureMessage
        {
            get { return !string.IsNullOrEmpty(FailureMessage); }
        }

        public string FailureDisplayText
        {
            get { return HasFailureMessage ? L.Versions.VersionsLoadFailed + "：" + FailureMessage : L.Versions.VersionsLoadFailed; }
        }

        public bool ShowFabricApi
        {
            get { return Loader == VersionLoader.Fabric; }
        }

        public event EventHandler AddOnChanged;

        public bool WithFabricApi
        {
            get { return _withFabricApi; }
            set
            {
                if (Set(ref _withFabricApi, value, "WithFabricApi"))
                {
                    AddOnChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public bool ShowQsl
        {
            get { return Loader == VersionLoader.Quilt; }
        }

        public bool WithQsl
        {
            get { return _withQsl; }
            set
            {
                if (Set(ref _withQsl, value, "WithQsl"))
                {
                    AddOnChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public bool ShowOptiFine
        {
            get { return false; }
        }

        public bool WithOptiFine
        {
            get { return _withOptiFine; }
            set
            {
                if (Set(ref _withOptiFine, value, "WithOptiFine"))
                {
                    AddOnChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        private bool _canOptiFine;
        private string _optiFineHint = string.Empty;
        private bool _showLiteLoader;

        public bool CanOptiFine
        {
            get { return _canOptiFine; }
            internal set { Set(ref _canOptiFine, value, "CanOptiFine"); }
        }

        public string OptiFineHint
        {
            get { return _optiFineHint; }
            internal set { Set(ref _optiFineHint, value, "OptiFineHint"); }
        }

        public bool ShowLiteLoader
        {
            get { return _showLiteLoader; }
            internal set { Set(ref _showLiteLoader, value, "ShowLiteLoader"); }
        }

        public bool WithLiteLoader
        {
            get { return _withLiteLoader; }
            set
            {
                if (Set(ref _withLiteLoader, value, "WithLiteLoader"))
                {
                    AddOnChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public List<LoaderVersionItemViewModel> Versions { get; internal set; } = new List<LoaderVersionItemViewModel>();

        internal void RefreshLocalized()
        {
            RaisePropertyChanged("Label");
            RaisePropertyChanged("Description");
            RaisePropertyChanged("FailureDisplayText");
        }

        private bool Set<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            RaisePropertyChanged(propertyName);
            return true;
        }
    }

    public sealed class LoaderVersionItemViewModel : ViewModelBase
    {
        private bool _isCompatibleWithForge;
        private bool _isIncompatibleWithForge;
        private string _badgeText = string.Empty;
        private string _label = string.Empty;

        public string Value { get; set; }

        public string Version { get; set; }

        public string Label
        {
            get { return _label; }
            set
            {
                string next = value ?? string.Empty;
                if (!string.Equals(_label, next, StringComparison.Ordinal))
                {
                    _label = next;
                    RaisePropertyChanged("Label");
                }
            }
        }

        public bool IsLatest { get; set; }

        public bool IsStable { get; set; }

        public bool IsPreview { get; set; }

        public bool IsInstalled { get; set; }

        public bool IsCompatibleWithForge
        {
            get { return _isCompatibleWithForge; }
            set
            {
                if (_isCompatibleWithForge != value)
                {
                    _isCompatibleWithForge = value;
                    RaisePropertyChanged("IsCompatibleWithForge");
                }
            }
        }

        public bool IsIncompatibleWithForge
        {
            get { return _isIncompatibleWithForge; }
            set
            {
                if (_isIncompatibleWithForge != value)
                {
                    _isIncompatibleWithForge = value;
                    RaisePropertyChanged("IsIncompatibleWithForge");
                }
            }
        }

        public string BadgeText
        {
            get { return _badgeText; }
            set
            {
                if (!string.Equals(_badgeText, value, StringComparison.Ordinal))
                {
                    _badgeText = value ?? string.Empty;
                    RaisePropertyChanged("BadgeText");
                }
            }
        }

        public string CompatibleForgeVersion { get; set; }
    }
}
