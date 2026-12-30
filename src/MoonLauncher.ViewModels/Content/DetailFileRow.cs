using System;
using System.Globalization;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Content
{
    public enum DetailFileBadgeKind
    {
        Release,
        Beta,
        Alpha,
    }

    public sealed class DetailFileRow : ViewModelBase
    {
        private readonly Action<ProjectFileEntry> _onSelected;
        private bool _isSelected;

        public DetailFileRow(ProjectFileEntry entry)
            : this(entry, null, true)
        {
        }

        public DetailFileRow(ProjectFileEntry entry, Action<ProjectFileEntry> onSelected)
            : this(entry, onSelected, true)
        {
        }

        public DetailFileRow(ProjectFileEntry entry, Action<ProjectFileEntry> onSelected, bool isCompatible)
        {
            if (entry == null)
            {
                throw new ArgumentNullException("entry");
            }

            Entry = entry;
            _onSelected = onSelected;
            IsCompatible = isCompatible;
            TypeBadgeKind = ParseBadgeKind(entry.ReleaseType);
        }

        public ProjectFileEntry Entry { get; private set; }

        public bool IsCompatible { get; private set; }

        public bool ShowIncompatibleBadge { get { return !IsCompatible; } }

        public string IncompatibleBadgeText { get { return L.ContentUi.Incompatible; } }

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
                if (value && _onSelected != null)
                {
                    _onSelected(Entry);
                }
            }
        }

        public void SetSelected(bool selected)
        {
            if (_isSelected == selected)
            {
                return;
            }

            _isSelected = selected;
            RaisePropertyChanged("IsSelected");
        }

        public string Name
        {
            get { return Entry.DisplayName ?? Entry.FileName; }
        }

        public string MetaText
        {
            get
            {
                if (Entry.Size <= 0)
                {
                    return PublishDateText;
                }

                return PublishDateText.Length == 0 ? FormatSize(Entry.Size) : PublishDateText + " · " + FormatSize(Entry.Size);
            }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1024 * 1024)
            {
                return (bytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture) + " MB";
            }

            if (bytes >= 1024)
            {
                return (bytes / 1024.0).ToString("F0", CultureInfo.InvariantCulture) + " KB";
            }

            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        public string GameVersionText
        {
            get
            {
                return Entry.GameVersions.Count == 0
                    ? string.Empty
                    : L.ContentUi.PackVersionLabel + "：" + string.Join(", ", Entry.GameVersions.ToArray());
            }
        }

        public bool HasGameVersionText { get { return Entry.GameVersions.Count > 0; } }

        public DetailFileBadgeKind TypeBadgeKind { get; private set; }

        public string TypeLabel
        {
            get
            {
                switch (TypeBadgeKind)
                {
                    case DetailFileBadgeKind.Beta:
                        return L.ContentUi.TypeBeta;
                    case DetailFileBadgeKind.Alpha:
                        return L.ContentUi.TypeAlpha;
                    default:
                        return L.ContentUi.TypeRelease;
                }
            }
        }

        public bool IsRelease { get { return TypeBadgeKind == DetailFileBadgeKind.Release; } }

        public bool IsBeta { get { return TypeBadgeKind == DetailFileBadgeKind.Beta; } }

        public bool IsAlpha { get { return TypeBadgeKind == DetailFileBadgeKind.Alpha; } }

        public string PublishDateText
        {
            get
            {
                return Entry.PublishTime.HasValue
                    ? Entry.PublishTime.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : string.Empty;
            }
        }

        private static DetailFileBadgeKind ParseBadgeKind(string releaseType)
        {
            if (string.Equals(releaseType, "beta", StringComparison.OrdinalIgnoreCase))
            {
                return DetailFileBadgeKind.Beta;
            }

            return string.Equals(releaseType, "alpha", StringComparison.OrdinalIgnoreCase)
                ? DetailFileBadgeKind.Alpha
                : DetailFileBadgeKind.Release;
        }
    }
}
