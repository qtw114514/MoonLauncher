using System;
using System.Collections.Generic;
using MoonLauncher.Core.Content;

namespace MoonLauncher.ViewModels.Content
{
    public sealed class SearchResultRow : ViewModelBase
    {
        private byte[] _icon;
        private IList<ContentCategoryBadge> _categoryBadges;
        private string _displayName;

        internal SearchResultRow(SearchHit hit)
        {
            if (hit == null)
            {
                throw new ArgumentNullException("hit");
            }

            Hit = hit;
            _displayName = hit.Name;
        }

        public SearchHit Hit { get; private set; }

        public IList<ContentCategoryBadge> CategoryBadges
        {
            get { return _categoryBadges ?? (_categoryBadges = ContentCategoryBadge.Build(Hit.Categories)); }
        }

        public bool HasCategoryBadges { get { return CategoryBadges.Count > 0; } }

        public ContentSource Source { get { return Hit.Source; } }

        public string ProjectId { get { return Hit.ProjectId; } }

        public string Name { get { return _displayName; } }

        internal void SetChineseName(string chineseName)
        {
            if (string.IsNullOrWhiteSpace(chineseName))
            {
                return;
            }

            string clean = chineseName.Trim();
            string original = Hit.Name ?? string.Empty;
            if (original.IndexOfAny(new[] { '一', '中' }) >= 0 || HasCjk(original))
            {
                return;
            }
            if (string.Equals(clean, original, StringComparison.OrdinalIgnoreCase)
                || original.IndexOf(clean, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            string updated = original + "（" + clean + "）";
            if (!string.Equals(_displayName, updated, StringComparison.Ordinal))
            {
                _displayName = updated;
                RaisePropertyChanged("Name");
            }
        }

        private static bool HasCjk(string value)
        {
            foreach (char c in value)
            {
                if (c >= '一' && c <= '鿿')
                {
                    return true;
                }
            }
            return false;
        }

        public string Author { get { return Hit.Author; } }

        public string Description { get { return Hit.Description; } }

        public string LoaderLabel { get { return Hit.LoaderLabel; } }

        public long Downloads { get { return Hit.Downloads; } }

        public string IconUrl { get { return Hit.IconUrl; } }

        public DateTime? UpdatedAtUtc { get { return Hit.UpdatedAtUtc; } }

        public DateTime? CreatedAtUtc { get { return Hit.CreatedAtUtc; } }

        // 行底时间信息：缺日期（含提供方占位 MinValue）时给空串，由 StringNotEmptyConverter 隐藏
        public string UpdatedText
        {
            get
            {
                DateTime? value = UpdatedAtUtc;
                return value.HasValue && value.Value.Year > 1
                    ? value.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                    : string.Empty;
            }
        }

        public List<string> GameVersions { get { return Hit.GameVersions; } }

        public byte[] Icon { get { return _icon; } }

        public bool HasIcon { get { return _icon != null && _icon.Length > 0; } }

        internal void SetIcon(byte[] icon)
        {
            _icon = icon;
            RaisePropertyChanged("Icon");
            RaisePropertyChanged("HasIcon");
        }
    }
}
