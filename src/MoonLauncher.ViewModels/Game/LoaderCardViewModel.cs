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
                    case VersionLoader.OptiFine:
                    case VersionLoader.LiteLoader:
                        return "OptiFine";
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

        public bool IsSelected
        {
            get { return _isSelected; }
            internal set { Set(ref _isSelected, value, "IsSelected"); }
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

        public bool ShowFabricApi
        {
            get { return Loader == VersionLoader.Fabric; }
        }

        public bool WithFabricApi
        {
            get { return _withFabricApi; }
            set { Set(ref _withFabricApi, value, "WithFabricApi"); }
        }

        public bool ShowQsl
        {
            get { return Loader == VersionLoader.Quilt; }
        }

        public bool WithQsl
        {
            get { return _withQsl; }
            set { Set(ref _withQsl, value, "WithQsl"); }
        }

        public bool ShowOptiFine
        {
            get { return true; }
        }

        public bool WithOptiFine
        {
            get { return _withOptiFine; }
            set { Set(ref _withOptiFine, value, "WithOptiFine"); }
        }

        public bool CanOptiFine { get; internal set; }

        public string OptiFineHint { get; internal set; }

        public bool ShowLiteLoader { get; internal set; }

        public bool WithLiteLoader
        {
            get { return _withLiteLoader; }
            set { Set(ref _withLiteLoader, value, "WithLiteLoader"); }
        }

        public List<LoaderVersionItemViewModel> Versions { get; internal set; } = new List<LoaderVersionItemViewModel>();

        internal void RefreshLocalized()
        {
            RaisePropertyChanged("Label");
            RaisePropertyChanged("Description");
        }

        private void Set<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return;
            }

            field = value;
            RaisePropertyChanged(propertyName);
        }
    }

    public sealed class LoaderVersionItemViewModel
    {
        public string Value { get; set; }

        public string Version { get; set; }

        public string Label { get; set; }

        public bool IsLatest { get; set; }

        public bool IsStable { get; set; }

        public bool IsPreview { get; set; }

        public bool IsInstalled { get; set; }

        public bool IsCompatibleWithForge { get; set; }

        public bool IsIncompatibleWithForge { get; set; }

        public string BadgeText { get; set; }

        public string CompatibleForgeVersion { get; set; }
    }
}
