using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Worlds;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class WorldItemViewModel : ViewModelBase
    {
        private readonly WorldEntry _entry;

        public WorldItemViewModel(WorldEntry entry)
        {
            _entry = entry;
        }

        public WorldEntry Entry { get { return _entry; } }
        public string DirectoryName { get { return _entry.DirectoryName; } }
        public string DisplayName { get { return _entry.LevelName; } }
        public string VersionText { get { return string.IsNullOrEmpty(_entry.VersionName) ? L.VersionSettings.WorldVersionUnknown : _entry.VersionName; } }
        public bool HasError { get { return _entry.HasError; } }
        public string StatusText { get { return _entry.HasError ? L.VersionSettings.WorldLevelError : _entry.DirectoryName; } }

        public void RefreshLocalization()
        {
            RaisePropertyChanged("VersionText");
            RaisePropertyChanged("StatusText");
        }
    }

    // 版本设置页世界分栏：扫描生效 saves 目录、level.dat 元数据、打开目录、备份与安全删除
    public sealed class VersionWorldsViewModel : ViewModelBase
    {
        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;
        private readonly IDialogService _dialogs;
        private readonly IShellService _shell;
        private readonly WorldService _service;
        private readonly List<WorldItemViewModel> _allWorlds = new List<WorldItemViewModel>();

        private string _versionId;
        private string _isolation;
        private VersionLoader _loader;
        private string _savesDir;
        private string _versionDir;
        private int _refreshGeneration;
        private string _searchText = string.Empty;
        private bool _isLoading;
        private bool _isOperating;
        private string _error;

        public VersionWorldsViewModel(
            GameRepo repo,
            CoreSettings settings,
            IDialogService dialogs,
            IShellService shell = null,
            WorldService service = null)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            if (dialogs == null) throw new ArgumentNullException("dialogs");

            _repo = repo;
            _settings = settings;
            _dialogs = dialogs;
            _shell = shell;
            _service = service ?? new WorldService();

            Worlds = new ObservableCollection<WorldItemViewModel>();
            RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => HasVersion);
            OpenSavesFolderCommand = new RelayCommand(OpenSavesFolder, () => _shell != null && HasVersion);
            OpenWorldCommand = new RelayCommand(
                parameter => OpenWorld(parameter as WorldItemViewModel),
                parameter => parameter is WorldItemViewModel && _shell != null);
            BackupWorldCommand = new AsyncRelayCommand(
                parameter => BackupWorldAsync(parameter as WorldItemViewModel),
                parameter => parameter is WorldItemViewModel && HasVersion && !IsOperating);
            DeleteWorldCommand = new AsyncRelayCommand(
                parameter => DeleteWorldAsync(parameter as WorldItemViewModel),
                parameter => parameter is WorldItemViewModel && HasVersion && !IsOperating);
        }

        public ObservableCollection<WorldItemViewModel> Worlds { get; private set; }

        public AsyncRelayCommand RefreshCommand { get; private set; }
        public RelayCommand OpenSavesFolderCommand { get; private set; }
        public RelayCommand OpenWorldCommand { get; private set; }
        public AsyncRelayCommand BackupWorldCommand { get; private set; }
        public AsyncRelayCommand DeleteWorldCommand { get; private set; }

        public Action<string> ToastRequested { get; set; }

        public bool HasVersion { get { return !string.IsNullOrEmpty(_versionId); } }
        public string SavesDirectory { get { return _savesDir ?? string.Empty; } }

        public string SearchText
        {
            get { return _searchText; }
            set
            {
                value = value ?? string.Empty;
                if (_searchText == value) return;
                _searchText = value;
                RaisePropertyChanged("SearchText");
                ApplyFilter();
            }
        }

        public bool IsLoading
        {
            get { return _isLoading; }
            private set
            {
                if (_isLoading == value) return;
                _isLoading = value;
                RaisePropertyChanged("IsLoading");
                RaiseEmptyStates();
            }
        }

        public bool IsOperating
        {
            get { return _isOperating; }
            private set
            {
                if (_isOperating == value) return;
                _isOperating = value;
                RaisePropertyChanged("IsOperating");
                BackupWorldCommand.RaiseCanExecuteChanged();
                DeleteWorldCommand.RaiseCanExecuteChanged();
            }
        }

        public string Error
        {
            get { return _error ?? string.Empty; }
            private set
            {
                _error = value;
                RaisePropertyChanged("Error");
                RaisePropertyChanged("HasError");
                RaiseEmptyStates();
            }
        }

        public bool HasError { get { return !string.IsNullOrEmpty(_error); } }
        public bool IsEmpty { get { return !IsLoading && !HasError && Worlds.Count == 0; } }
        public string EmptyText { get { return string.IsNullOrWhiteSpace(SearchText) ? L.VersionSettings.NoWorlds : L.VersionSettings.NoMatchingItems; } }

        public string Lead { get { return L.VersionSettings.WorldsLead; } }
        public string SearchPlaceholder { get { return L.VersionSettings.SearchWorldsPlaceholder; } }
        public string RefreshLabel { get { return L.VersionSettings.Refresh; } }
        public string OpenSavesFolderLabel { get { return L.VersionSettings.OpenSavesFolder; } }
        public string OpenWorldFolderLabel { get { return L.VersionSettings.OpenWorldFolder; } }
        public string BackupLabel { get { return L.VersionSettings.BackupWorld; } }
        public string DeleteLabel { get { return L.ContentUi.Delete; } }

        public void SetTarget(string versionId, string isolation, VersionLoader loader, bool force = false)
        {
            if (!force
                && string.Equals(_versionId, versionId, PlatformInfo.PathComparison)
                && string.Equals(_isolation, isolation, StringComparison.Ordinal)
                && _loader == loader)
            {
                return;
            }

            _versionId = string.IsNullOrWhiteSpace(versionId) ? null : versionId;
            _isolation = isolation;
            _loader = loader;
            if (_versionId == null)
            {
                _savesDir = null;
                _versionDir = null;
            }
            else
            {
                VersionLoader effectiveLoader = ContentDirResolver.DetectLoader(_repo, _versionId, loader);
                string effectiveIsolation = string.IsNullOrWhiteSpace(isolation)
                    ? ContentDirResolver.ResolveIsolation(_repo, _settings, _versionId)
                    : isolation;
                _savesDir = ContentDirs.GetSavesDir(_repo, _versionId, effectiveLoader, effectiveIsolation);
                _versionDir = _repo.VersionDir(_versionId);
            }

            RaisePropertyChanged("HasVersion");
            RaisePropertyChanged("SavesDirectory");
            RefreshCommand.RaiseCanExecuteChanged();
            OpenSavesFolderCommand.RaiseCanExecuteChanged();
            BackupWorldCommand.RaiseCanExecuteChanged();
            DeleteWorldCommand.RaiseCanExecuteChanged();
            var ignored = RefreshAsync();
        }

        public async Task RefreshAsync()
        {
            int generation = ++_refreshGeneration;
            string savesDir = _savesDir;
            if (string.IsNullOrEmpty(_versionId) || string.IsNullOrEmpty(savesDir))
            {
                _allWorlds.Clear();
                Worlds.Clear();
                IsLoading = false;
                Error = null;
                return;
            }

            IsLoading = true;
            Error = null;
            try
            {
                List<WorldEntry> entries = await Task.Run(() => _service.Scan(savesDir)).ConfigureAwait(true);
                if (generation != _refreshGeneration) return;

                _allWorlds.Clear();
                foreach (WorldEntry entry in entries)
                {
                    _allWorlds.Add(new WorldItemViewModel(entry));
                }

                ApplyFilter();
            }
            catch (Exception ex)
            {
                if (generation != _refreshGeneration) return;
                Error = ex.Message;
            }
            finally
            {
                if (generation == _refreshGeneration) IsLoading = false;
            }
        }

        public void RefreshLocalized()
        {
            foreach (WorldItemViewModel item in _allWorlds)
            {
                item.RefreshLocalization();
            }

            RaisePropertyChanged("Lead");
            RaisePropertyChanged("SearchPlaceholder");
            RaisePropertyChanged("RefreshLabel");
            RaisePropertyChanged("OpenSavesFolderLabel");
            RaisePropertyChanged("OpenWorldFolderLabel");
            RaisePropertyChanged("BackupLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("EmptyText");
        }

        private void OpenSavesFolder()
        {
            if (_shell == null || string.IsNullOrEmpty(_savesDir)) return;
            Directory.CreateDirectory(_savesDir);
            _shell.OpenFolder(_savesDir);
        }

        private void OpenWorld(WorldItemViewModel item)
        {
            if (_shell == null || item == null) return;
            try
            {
                string path = WorldService.EnsureWorldPath(_savesDir, item.DirectoryName);
                _shell.OpenFolder(path);
            }
            catch (Exception ex)
            {
                Error = ex.Message;
            }
        }

        private async Task BackupWorldAsync(WorldItemViewModel item)
        {
            string targetVersion = _versionId;
            string savesDir = _savesDir;
            string versionDir = _versionDir;
            if (item == null || string.IsNullOrEmpty(versionDir) || string.IsNullOrEmpty(savesDir)) return;
            string directoryName = item.DirectoryName;
            IsOperating = true;
            Error = null;
            try
            {
                string backupPath = await Task.Run(() => _service.Backup(savesDir, versionDir, directoryName)).ConfigureAwait(true);
                Notify(string.Format(L.VersionSettings.WorldBackedUpFormat, Path.GetFileName(backupPath)));
            }
            catch (Exception ex)
            {
                if (string.Equals(targetVersion, _versionId, StringComparison.Ordinal))
                {
                    Error = ex.Message;
                }

                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(true);
            }
            finally
            {
                IsOperating = false;
            }
        }

        private async Task DeleteWorldAsync(WorldItemViewModel item)
        {
            string targetVersion = _versionId;
            string savesDir = _savesDir;
            if (item == null || string.IsNullOrEmpty(savesDir)) return;
            string directoryName = item.DirectoryName;
            string displayName = item.DisplayName;
            bool confirmed = await _dialogs.ShowConfirmAsync(
                L.VersionSettings.DeleteWorldTitle,
                string.Format(L.VersionSettings.DeleteWorldConfirmFormat, displayName)).ConfigureAwait(true);
            if (!confirmed) return;

            if (!string.Equals(targetVersion, _versionId, StringComparison.Ordinal)
                || !string.Equals(savesDir, _savesDir, PlatformInfo.PathComparison))
            {
                return;
            }

            IsOperating = true;
            Error = null;
            try
            {
                Func<string, bool> recycle = _shell == null ? (Func<string, bool>)null : _shell.TryMoveToRecycle;
                await Task.Run(() => _service.Delete(savesDir, directoryName, recycle)).ConfigureAwait(true);
                if (string.Equals(targetVersion, _versionId, StringComparison.Ordinal))
                {
                    await RefreshAsync().ConfigureAwait(true);
                }

                Notify(string.Format(L.VersionSettings.WorldDeletedFormat, displayName));
            }
            catch (Exception ex)
            {
                if (string.Equals(targetVersion, _versionId, StringComparison.Ordinal))
                {
                    Error = ex.Message;
                }

                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(true);
            }
            finally
            {
                IsOperating = false;
            }
        }

        private void ApplyFilter()
        {
            Worlds.Clear();
            foreach (WorldItemViewModel item in _allWorlds)
            {
                if (string.IsNullOrWhiteSpace(SearchText)
                    || item.DisplayName.IndexOf(SearchText.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0
                    || item.DirectoryName.IndexOf(SearchText.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0)
                {
                    Worlds.Add(item);
                }
            }

            RaiseEmptyStates();
        }

        private void RaiseEmptyStates()
        {
            RaisePropertyChanged("IsEmpty");
            RaisePropertyChanged("EmptyText");
        }

        private void Notify(string message)
        {
            var handler = ToastRequested;
            if (handler != null && !string.IsNullOrEmpty(message)) handler(message);
        }
    }
}
