using System.Globalization;
using System.Text;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.ViewModels.Ui.More
{
    public static class UpdateDialogPrompt
    {
        public static string BuildTitle(UpdateCheckResult result)
        {
            return result != null && result.IsForced
                ? L.More.ForcedUpdateTitle
                : L.Updates.ConfirmTitle;
        }

        public static string BuildMessage(UpdateCheckResult result)
        {
            if (result == null || result.Artifact == null)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            string current = result.CurrentVersion == null ? string.Empty : result.CurrentVersion.Text;
            builder.AppendLine(string.Format(L.Updates.ConfirmVersionFormat, current, result.Artifact.Version));
            if (result.Artifact.Size > 0)
            {
                builder.AppendLine(string.Format(L.Updates.ConfirmSizeFormat, FormatBytes(result.Artifact.Size)));
            }

            if (result.IsForced)
            {
                builder.AppendLine();
                builder.AppendLine(string.Format(L.More.ForcedUpdateFormat, result.Artifact.Version));
            }

            builder.AppendLine();
            builder.AppendLine(L.Updates.ChangelogHeading);
            string notes = result.Feed == null ? null : result.Feed.Notes;
            builder.Append(string.IsNullOrWhiteSpace(notes) ? L.Updates.ChangelogEmpty : notes.Trim());
            return builder.ToString();
        }

        public static string FormatBytes(long bytes)
        {
            const double kilobyte = 1024.0;
            const double megabyte = 1024.0 * 1024.0;
            const double gigabyte = 1024.0 * 1024.0 * 1024.0;

            if (bytes >= gigabyte)
            {
                return (bytes / gigabyte).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            }

            if (bytes >= megabyte)
            {
                return (bytes / megabyte).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            }

            if (bytes >= kilobyte)
            {
                return (bytes / kilobyte).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            }

            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }
    }
}
