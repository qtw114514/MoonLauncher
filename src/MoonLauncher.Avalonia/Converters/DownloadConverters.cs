using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Maintenance;

namespace MoonLauncher.Avalonia.Converters
{
    public sealed class VersionTypeLabelConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string type = value as string;
            if (type == "release")
            {
                return L.Versions.TypeRelease;
            }

            if (type == "snapshot")
            {
                return L.Versions.TypeSnapshot;
            }

            if (type == "old_alpha" || type == "old_beta" || type == "legacy")
            {
                return L.Versions.TypeLegacy;
            }

            if (type == "april_fools" || type == "fools")
            {
                return L.Versions.TypeFools;
            }

            return type ?? string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class VersionSubtitleConverter : IMultiValueConverter
    {
        public object Convert(IList<object> values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values == null || values.Count < 2)
            {
                return string.Empty;
            }

            string label = new VersionTypeLabelConverter().Convert(values[0], typeof(string), null, culture) as string
                ?? string.Empty;
            if (values[1] is DateTime)
            {
                string date = ((DateTime)values[1]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return label.Length == 0 ? date : label + " · " + date;
            }

            return label;
        }
    }

    public sealed class ContentSourceLabelConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is ContentSource)
            {
                return (ContentSource)value == ContentSource.CurseForge
                    ? L.ContentUi.CurseForge
                    : L.ContentUi.Modrinth;
            }

            return string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class DownloadsTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is long))
            {
                return string.Empty;
            }

            long downloads = (long)value;
            if (downloads <= 0)
            {
                return string.Empty;
            }

            bool chinese = L.Culture != null && L.Culture.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            string text;
            if (chinese)
            {
                if (downloads >= 100000000L)
                {
                    text = string.Format(L.ContentUi.DownloadCountYi, (downloads / 100000000.0).ToString("0.0", CultureInfo.InvariantCulture));
                }
                else if (downloads >= 10000L)
                {
                    text = string.Format(L.ContentUi.DownloadCountWan, (downloads / 10000.0).ToString(downloads >= 1000000L ? "0" : "0.0", CultureInfo.InvariantCulture));
                }
                else
                {
                    text = downloads.ToString("N0", CultureInfo.InvariantCulture);
                }
            }
            else
            {
                if (downloads >= 1000000000L)
                {
                    text = string.Format(L.ContentUi.DownloadCountBillion, (downloads / 1000000000.0).ToString("0.0", CultureInfo.InvariantCulture));
                }
                else if (downloads >= 1000000L)
                {
                    text = string.Format(L.ContentUi.DownloadCountMillion, (downloads / 1000000.0).ToString("0.0", CultureInfo.InvariantCulture));
                }
                else
                {
                    text = downloads.ToString("N0", CultureInfo.InvariantCulture);
                }
            }

            return string.Format(L.ContentUi.DownloadCountFormat, text);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class SectionIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string section = value as string;
            string key = "Icon.Cube";
            if (section == "mod")
            {
                key = "Icon.Mod";
            }
            else if (section == "pack")
            {
                key = "Icon.Pack";
            }
            else if (section == "resource")
            {
                key = "Icon.Image";
            }
            else if (section == "shader")
            {
                key = "Icon.Shader";
            }
            else if (section == "data")
            {
                key = "Icon.Data";
            }
            else if (section == "world")
            {
                key = "Icon.Globe";
            }

            Application app = Application.Current;
            object resolved;
            if (app != null && app.Resources.TryGetResource(key, app.ActualThemeVariant, out resolved) && resolved is Geometry geometry)
            {
                return geometry;
            }

            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class FirstGameVersionConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            IList<string> versions = value as IList<string>;
            if (versions == null || versions.Count == 0)
            {
                return string.Empty;
            }

            return versions[0];
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class GameVersionRangeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var versions = value as IList<string>;
            if (versions == null || versions.Count == 0)
            {
                return string.Empty;
            }

            string min = null;
            string max = null;
            for (int i = 0; i < versions.Count; i++)
            {
                string version = versions[i];
                if (string.IsNullOrWhiteSpace(version))
                {
                    continue;
                }
                if (min == null || ViewModels.Content.DetailFileGroup.CompareGameVersions(version, min) < 0)
                {
                    min = version;
                }
                if (max == null || ViewModels.Content.DetailFileGroup.CompareGameVersions(version, max) > 0)
                {
                    max = version;
                }
            }

            if (min == null)
            {
                return string.Empty;
            }
            return string.Equals(min, max, StringComparison.OrdinalIgnoreCase) ? min : min + " ~ " + max;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class DetailByLineConverter : IMultiValueConverter
    {
        public object Convert(IList<object> values, Type targetType, object parameter, CultureInfo culture)
        {
            string author = values.Count > 0 ? values[0] as string : null;
            object sourceValue = values.Count > 1 ? values[1] : null;
            string source = string.Empty;
            if (sourceValue is ContentSource contentSource)
            {
                source = contentSource == ContentSource.CurseForge ? "CurseForge" : "Modrinth";
            }

            if (string.IsNullOrEmpty(author))
            {
                return source;
            }

            return string.IsNullOrEmpty(source) ? author : author + " · " + source;
        }
    }

    public sealed class SourceStatusConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            SourceConnectivityResult result = value as SourceConnectivityResult;
            if (result == null)
            {
                return string.Empty;
            }

            if (!result.IsReachable)
            {
                return L.More.SourceUnreachable;
            }

            return L.More.SourceReachable + " · " + result.LatencyMilliseconds + " ms";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class StringNotEmptyConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return !string.IsNullOrEmpty(value as string);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class FirstNonEmptyConverter : IMultiValueConverter
    {
        public object Convert(IList<object> values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                {
                    string text = values[i] as string;
                    if (!string.IsNullOrEmpty(text))
                    {
                        return text;
                    }
                }
            }

            return string.Empty;
        }
    }

    public sealed class BoolToOpacityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool && (bool)value ? 1.0 : 0.42;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}