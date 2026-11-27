using System;
using System.Globalization;
using MoonLauncher.Core.Content;

namespace MoonLauncher.ViewModels.Content
{
    // 版本选择对话框的行模型：把 ProjectFileEntry 预格式化成可直接绑定的文本
    public sealed class VersionPickerItem
    {
        public VersionPickerItem(ProjectFileEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException("entry");
            }

            Entry = entry;
        }

        public ProjectFileEntry Entry { get; private set; }

        public string Name
        {
            get { return string.IsNullOrEmpty(Entry.DisplayName) ? Entry.FileName : Entry.DisplayName; }
        }

        public string MetaText
        {
            get
            {
                string text = string.Join(", ", Entry.GameVersions.ToArray());
                if (Entry.Loaders.Count > 0)
                {
                    text = Append(text, string.Join(", ", Entry.Loaders.ToArray()));
                }

                // release 是常态不标注，beta/alpha 才值得提醒
                if (!string.IsNullOrEmpty(Entry.ReleaseType)
                    && !string.Equals(Entry.ReleaseType, "release", StringComparison.OrdinalIgnoreCase))
                {
                    text = Append(text, Entry.ReleaseType);
                }

                return Append(text, FormatSize(Entry.Size));
            }
        }

        private static string Append(string text, string part)
        {
            if (string.IsNullOrEmpty(part))
            {
                return text;
            }

            return text.Length == 0 ? part : text + " · " + part;
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 0)
            {
                return string.Empty;
            }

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
    }
}
