using System;
using System.Collections.Generic;
using MoonLauncher.Core.Content;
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
        public const string World = "world";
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

    public sealed class ContentCategoryBadge
    {
        private ContentCategoryBadge(string key)
        {
            Key = key;
        }

        public string Key { get; private set; }

        public string Label { get { return ContentCategories.DisplayName(Key); } }

        public bool CanSearch { get { return !string.Equals(Key, ContentCategories.Other, StringComparison.Ordinal); } }

        public static IList<ContentCategoryBadge> Build(IList<string> categories)
        {
            var badges = new List<ContentCategoryBadge>();
            if (categories != null)
            {
                for (int i = 0; i < categories.Count; i++)
                {
                    string key = categories[i];
                    if (string.IsNullOrEmpty(key))
                    {
                        continue;
                    }

                    bool exists = false;
                    for (int j = 0; j < badges.Count; j++)
                    {
                        if (string.Equals(badges[j].Key, key, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists)
                    {
                        badges.Add(new ContentCategoryBadge(key));
                    }
                }
            }

            if (badges.Count == 0)
            {
                badges.Add(new ContentCategoryBadge(ContentCategories.Other));
            }

            return badges;
        }
    }
}
