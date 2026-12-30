using System;
using System.Collections.Generic;
using System.Globalization;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Content
{
    public sealed class DetailFileGroup : ViewModelBase
    {
        private bool _isExpanded;

        private DetailFileGroup(string groupKey, bool isCompatible)
        {
            GroupKey = groupKey;
            IsCompatible = isCompatible;
            Items = new List<DetailFileRow>();
            ToggleCommand = new RelayCommand(Toggle, null);
        }

        public string GroupKey { get; private set; }

        public bool IsCompatible { get; private set; }

        public bool ShowIncompatibleBadge { get { return !IsCompatible; } }

        public string IncompatibleBadgeText { get { return L.ContentUi.Incompatible; } }

        public string Title
        {
            get
            {
                string version = GroupKey.Length == 0 ? L.ContentUi.UnknownVersion : GroupKey;
                return version + " · " + string.Format(CultureInfo.CurrentCulture, L.ContentUi.GroupCountFormat, Items.Count);
            }
        }

        public IList<DetailFileRow> Items { get; private set; }

        public bool IsExpanded
        {
            get { return _isExpanded; }
            set
            {
                if (_isExpanded == value)
                {
                    return;
                }

                _isExpanded = value;
                RaisePropertyChanged("IsExpanded");
            }
        }

        public RelayCommand ToggleCommand { get; private set; }

        public static IList<DetailFileGroup> Build(IList<ProjectFileEntry> files, string targetMcVersion)
        {
            return Build(files, targetMcVersion, null);
        }

        public static IList<DetailFileGroup> Build(
            IList<ProjectFileEntry> files,
            string targetMcVersion,
            Action<ProjectFileEntry> onSelected)
        {
            var groups = new List<DetailFileGroup>();
            var byVersion = new Dictionary<string, DetailFileGroup>(StringComparer.OrdinalIgnoreCase);
            if (files == null)
            {
                return groups;
            }

            for (int i = 0; i < files.Count; i++)
            {
                ProjectFileEntry file = files[i];
                if (file == null)
                {
                    continue;
                }

                if (file.GameVersions.Count == 0)
                {
                    AddToGroup(byVersion, groups, string.Empty, file, onSelected, targetMcVersion);
                    continue;
                }

                var addedVersions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int v = 0; v < file.GameVersions.Count; v++)
                {
                    string version = file.GameVersions[v] ?? string.Empty;
                    if (addedVersions.Add(version))
                    {
                        AddToGroup(byVersion, groups, version, file, onSelected, targetMcVersion);
                    }
                }
            }

            for (int i = 0; i < groups.Count; i++)
            {
                List<DetailFileRow> rows = groups[i].Items as List<DetailFileRow>;
                rows.Sort(CompareRows);
            }

            groups.Sort(CompareGroups);
            if (!string.IsNullOrWhiteSpace(targetMcVersion))
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    if (string.Equals(groups[i].GroupKey, targetMcVersion, StringComparison.OrdinalIgnoreCase))
                    {
                        DetailFileGroup match = groups[i];
                        groups.RemoveAt(i);
                        groups.Insert(0, match);
                        break;
                    }
                }
            }

            if (groups.Count > 0)
            {
                groups[0].IsExpanded = true;
            }

            return groups;
        }

        private void Toggle()
        {
            IsExpanded = !IsExpanded;
        }

        private static void AddToGroup(
            Dictionary<string, DetailFileGroup> byVersion,
            List<DetailFileGroup> groups,
            string version,
            ProjectFileEntry file,
            Action<ProjectFileEntry> onSelected,
            string targetMcVersion)
        {
            bool compatible = string.IsNullOrWhiteSpace(targetMcVersion)
                || (version.Length > 0 && string.Equals(version, targetMcVersion, StringComparison.OrdinalIgnoreCase));
            DetailFileGroup group;
            if (!byVersion.TryGetValue(version, out group))
            {
                group = new DetailFileGroup(version, compatible);
                byVersion.Add(version, group);
                groups.Add(group);
            }

            group.Items.Add(new DetailFileRow(file, onSelected, compatible));
        }

        private static int CompareRows(DetailFileRow left, DetailFileRow right)
        {
            if (left.Entry.PublishTime.HasValue && right.Entry.PublishTime.HasValue)
            {
                return right.Entry.PublishTime.Value.CompareTo(left.Entry.PublishTime.Value);
            }

            if (left.Entry.PublishTime.HasValue)
            {
                return -1;
            }

            return right.Entry.PublishTime.HasValue ? 1 : 0;
        }

        private static int CompareGroups(DetailFileGroup left, DetailFileGroup right)
        {
            if (left.GroupKey.Length == 0)
            {
                return right.GroupKey.Length == 0 ? 0 : 1;
            }

            if (right.GroupKey.Length == 0)
            {
                return -1;
            }

            return CompareGameVersions(right.GroupKey, left.GroupKey);
        }

        public static int CompareGameVersions(string left, string right)
        {
            string[] leftParts = (left ?? string.Empty).Split('.');
            string[] rightParts = (right ?? string.Empty).Split('.');
            int count = Math.Max(leftParts.Length, rightParts.Length);
            for (int i = 0; i < count; i++)
            {
                string leftPart = i < leftParts.Length ? leftParts[i] : "0";
                string rightPart = i < rightParts.Length ? rightParts[i] : "0";
                int leftNumber;
                int rightNumber;
                bool leftNumeric = int.TryParse(leftPart, NumberStyles.None, CultureInfo.InvariantCulture, out leftNumber);
                bool rightNumeric = int.TryParse(rightPart, NumberStyles.None, CultureInfo.InvariantCulture, out rightNumber);
                if (leftNumeric && rightNumeric)
                {
                    int comparison = leftNumber.CompareTo(rightNumber);
                    if (comparison != 0)
                    {
                        return comparison;
                    }

                    continue;
                }

                if (leftNumeric != rightNumeric)
                {
                    return leftNumeric ? 1 : -1;
                }

                int textComparison = string.CompareOrdinal(leftPart, rightPart);
                if (textComparison != 0)
                {
                    return textComparison;
                }
            }

            return 0;
        }
    }
}
