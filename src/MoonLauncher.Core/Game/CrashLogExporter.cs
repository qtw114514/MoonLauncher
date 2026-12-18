using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using MoonLauncher.Abstractions.Game;

namespace MoonLauncher.Core.Game
{
    public static class CrashLogExporter
    {
        public static string BuildReportText(CrashReport report)
        {
            var text = new StringBuilder();
            if (report == null)
            {
                return string.Empty;
            }

            for (int i = 0; i < report.Causes.Count; i++)
            {
                CrashCause cause = report.Causes[i];
                text.AppendLine("• " + cause.Message);
                if (!string.IsNullOrEmpty(cause.Details))
                {
                    text.AppendLine("  " + cause.Details);
                }
            }

            if (report.Suggestions.Count > 0)
            {
                text.AppendLine();
                for (int i = 0; i < report.Suggestions.Count; i++)
                {
                    text.AppendLine("• " + report.Suggestions[i]);
                }
            }

            return text.ToString();
        }

        public static void ExportZip(string destinationPath, CrashReport report, string launcherLogTail)
        {
            if (string.IsNullOrEmpty(destinationPath))
            {
                throw new ArgumentNullException("destinationPath");
            }

            string tempPath = destinationPath + ".tmp";
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }

                using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    string version = typeof(CrashLogExporter).Assembly.GetName().Version.ToString();
                    var summary = new StringBuilder();
                    summary.AppendLine("MoonLauncher " + version + " - " + (report == null ? string.Empty : report.Title));
                    summary.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    if (report != null && !string.IsNullOrEmpty(report.SourceLogName))
                    {
                        summary.AppendLine("Log: " + Path.GetFileName(report.SourceLogName));
                    }

                    summary.AppendLine();
                    summary.Append(BuildReportText(report));
                    WriteEntry(zip, "analysis.txt", summary.ToString());

                    string logName = SanitizeFileName(report == null ? null : report.SourceLogName);
                    if (!string.IsNullOrEmpty(logName)
                        && !string.Equals(logName, "analysis.txt", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(logName, "launcher.log", StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrEmpty(report.LogText))
                    {
                        WriteEntry(zip, logName, report.LogText);
                    }

                    if (!string.IsNullOrEmpty(launcherLogTail))
                    {
                        WriteEntry(zip, "launcher.log", launcherLogTail);
                    }
                }

                if (File.Exists(destinationPath))
                {
                    File.Delete(destinationPath);
                }

                File.Move(tempPath, destinationPath);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch (Exception) { }
                }
            }
        }

        public static string ReadTail(string path, int maxBytes)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long offset = Math.Max(0, stream.Length - maxBytes);
                stream.Seek(offset, SeekOrigin.Begin);
                var bytes = new byte[stream.Length - offset];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n == 0)
                    {
                        break;
                    }

                    read += n;
                }

                string text = Encoding.UTF8.GetString(bytes, 0, read);
                if (offset > 0)
                {
                    int newline = text.IndexOf('\n');
                    return newline >= 0 ? text.Substring(newline + 1) : string.Empty;
                }

                return text;
            }
        }

        private static void WriteEntry(ZipArchive zip, string name, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Fastest);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                writer.Write(content ?? string.Empty);
            }
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string fileName = Path.GetFileName(name.Replace('\\', '/'));
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                fileName = fileName.Replace(c, '_');
            }

            return fileName.Trim();
        }
    }
}
