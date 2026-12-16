using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Tui.Themes;
using Terminal.Gui;

namespace MoonLauncher.Tui.Services
{
    public sealed class FilePickerService : IFilePickerService
    {
        private readonly IUiDispatcher _dispatcher;

        public FilePickerService(IUiDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public Task<string> PickFileAsync(string filters)
        {
            return RunOnUiAsync(() =>
            {
                var dialog = new OpenDialog
                {
                    OpenMode = OpenMode.File,
                    AllowsMultipleSelection = false,
                    BorderStyle = LineStyle.Rounded,
                    ColorScheme = TuiTheme.Dialog,
                };
                ApplyFilters(dialog, filters);
                Application.Run(dialog);
                string result = !dialog.Canceled && dialog.FilePaths != null && dialog.FilePaths.Count > 0
                    ? dialog.FilePaths[0]
                    : null;
                dialog.Dispose();
                return result;
            });
        }

        public Task<string> PickFolderAsync()
        {
            return RunOnUiAsync(() =>
            {
                var dialog = new OpenDialog
                {
                    OpenMode = OpenMode.Directory,
                    AllowsMultipleSelection = false,
                    BorderStyle = LineStyle.Rounded,
                    ColorScheme = TuiTheme.Dialog,
                };
                Application.Run(dialog);
                string result = !dialog.Canceled && !string.IsNullOrEmpty(dialog.Path)
                    ? dialog.Path
                    : null;
                dialog.Dispose();
                return result;
            });
        }

        public Task<string> SaveFileAsync(string defaultName)
        {
            return RunOnUiAsync(() =>
            {
                var dialog = new SaveDialog
                {
                    BorderStyle = LineStyle.Rounded,
                    ColorScheme = TuiTheme.Dialog,
                };
                if (!string.IsNullOrEmpty(defaultName))
                {
                    dialog.Path = Path.Combine(Environment.CurrentDirectory, defaultName);
                }

                Application.Run(dialog);
                string result = !dialog.Canceled && !string.IsNullOrEmpty(dialog.Path)
                    ? dialog.Path
                    : null;
                dialog.Dispose();
                return result;
            });
        }

        private Task<string> RunOnUiAsync(Func<string> action)
        {
            var completion = new TaskCompletionSource<string>();
            _dispatcher.Post(() =>
            {
                try
                {
                    completion.TrySetResult(action());
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            });
            return completion.Task;
        }

        private static void ApplyFilters(OpenDialog dialog, string filters)
        {
            if (string.IsNullOrWhiteSpace(filters))
            {
                return;
            }

            string[] parts = filters.Split('|');
            var allowed = new List<IAllowedType>();
            for (int i = 0; i + 1 < parts.Length; i += 2)
            {
                string label = parts[i].Trim();
                string[] rawPatterns = parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries);
                var extensions = new List<string>();
                for (int j = 0; j < rawPatterns.Length; j++)
                {
                    string ext = rawPatterns[j].Trim();
                    if (ext == "*" || ext == "*.*")
                    {
                        continue;
                    }

                    if (ext.StartsWith("*.", StringComparison.Ordinal))
                    {
                        ext = ext.Substring(1);
                    }

                    if (ext.StartsWith(".", StringComparison.Ordinal))
                    {
                        extensions.Add(ext);
                    }
                }

                if (extensions.Count > 0)
                {
                    allowed.Add(new AllowedType(label, extensions.ToArray()));
                }
            }

            if (allowed.Count > 0)
            {
                dialog.AllowedTypes.Clear();
                for (int i = 0; i < allowed.Count; i++)
                {
                    dialog.AllowedTypes.Add(allowed[i]);
                }

                dialog.AllowedTypes.Add(new AllowedTypeAny());
            }
        }
    }
}
