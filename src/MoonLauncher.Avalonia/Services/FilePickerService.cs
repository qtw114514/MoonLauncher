using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class FilePickerService : IFilePickerService
    {
        public async Task<string> PickFileAsync(string filters)
        {
            IStorageProvider storage = Storage();
            if (storage == null)
            {
                return null;
            }

            IReadOnlyList<FilePickerFileType> types = ParseFilters(filters);
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                FileTypeFilter = types,
            });
            return files.Count == 0 ? null : files[0].TryGetLocalPath();
        }

        public async Task<string> PickFolderAsync()
        {
            IStorageProvider storage = Storage();
            if (storage == null)
            {
                return null;
            }

            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
            return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
        }

        public async Task<string> SaveFileAsync(string defaultName)
        {
            IStorageProvider storage = Storage();
            if (storage == null)
            {
                return null;
            }

            IStorageFile file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = defaultName,
                ShowOverwritePrompt = true,
            });
            return file == null ? null : file.TryGetLocalPath();
        }

        private static IStorageProvider Storage()
        {
            Window owner = App.MainWindow;
            return owner == null ? null : TopLevel.GetTopLevel(owner)?.StorageProvider;
        }

        private static IReadOnlyList<FilePickerFileType> ParseFilters(string filters)
        {
            var types = new List<FilePickerFileType>();
            if (string.IsNullOrWhiteSpace(filters))
            {
                return types;
            }

            string[] parts = filters.Split('|');
            for (int i = 0; i + 1 < parts.Length; i += 2)
            {
                var patterns = new List<string>();
                foreach (string pattern in parts[i + 1].Split(';'))
                {
                    if (!string.IsNullOrWhiteSpace(pattern))
                    {
                        patterns.Add(pattern.Trim());
                    }
                }

                types.Add(new FilePickerFileType(parts[i]) { Patterns = patterns });
            }

            return types;
        }
    }
}
