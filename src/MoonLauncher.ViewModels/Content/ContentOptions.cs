using System;
using MoonLauncher.Core.Game;

namespace MoonLauncher.ViewModels.Content
{
    public static class ContentSection
    {
        public const string Game = "game";
        public const string Mod = "mod";
        public const string Modpack = "pack";
        public const string ResourcePack = "resource";
        public const string Shader = "shader";
        public const string DataPack = "data";
    }

    public static class ContentSort
    {
        public const string Relevance = "relevance";
        public const string Downloads = "downloads";
        public const string Updated = "updated";
        public const string Newest = "newest";
    }

    public sealed class ContentFilterOption : ViewModelBase
    {
        private readonly Func<string> _label;
        private bool _isSelected;

        public ContentFilterOption(string value, Func<string> label)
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
            set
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

    public sealed class ContentLoaderOption
    {
        private readonly Func<string> _label;

        internal ContentLoaderOption(VersionLoader loader, bool isAll, Func<string> label)
        {
            Loader = loader;
            IsAll = isAll;
            _label = label;
        }

        public VersionLoader Loader { get; private set; }

        public bool IsAll { get; private set; }

        public string Label
        {
            get { return _label(); }
        }
    }
}
