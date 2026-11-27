using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;

namespace MoonLauncher.ViewModels.Content
{
    public sealed partial class ContentViewModel
    {
        private bool _isImporting;
        private bool _isImportDialogOpen;
        private string _importPackPath = string.Empty;
        private bool _hasImportPathError;
        private bool _isExporting;
        private string _operationProgress = string.Empty;
        private string _exportName = string.Empty;
        private string _exportVersion = "1.0.0";
        private string _exportSummary = string.Empty;
        private bool _isVersionPickerDialogOpen;
        private bool _isPickerLoading;
        private string _pickerErrorText = string.Empty;
        private IList<VersionPickerItem> _pickerFiles = new List<VersionPickerItem>();
        private VersionPickerItem _pickerSelectedFile;
        private SearchHit _pickerHit;

        public bool IsVersionPickerDialogOpen
        {
            get { return _isVersionPickerDialogOpen; }
            private set
            {
                if (_isVersionPickerDialogOpen == value)
                {
                    return;
                }

                _isVersionPickerDialogOpen = value;
                RaisePropertyChanged("IsVersionPickerDialogOpen");
            }
        }

        public bool IsPickerLoading
        {
            get { return _isPickerLoading; }
            private set
            {
                if (_isPickerLoading == value)
                {
                    return;
                }

                _isPickerLoading = value;
                RaisePropertyChanged("IsPickerLoading");
                ConfirmVersionPickerCommand.RaiseCanExecuteChanged();
            }
        }

        public string PickerErrorText
        {
            get { return _pickerErrorText; }
            private set
            {
                string next = value ?? string.Empty;
                if (_pickerErrorText == next)
                {
                    return;
                }

                _pickerErrorText = next;
                RaisePropertyChanged("PickerErrorText");
                RaisePropertyChanged("HasPickerError");
            }
        }

        public bool HasPickerError { get { return _pickerErrorText.Length > 0; } }

        public IList<VersionPickerItem> PickerFiles
        {
            get { return _pickerFiles; }
            private set
            {
                _pickerFiles = value ?? new List<VersionPickerItem>();
                RaisePropertyChanged("PickerFiles");
                RaisePropertyChanged("HasPickerFiles");
            }
        }

        public bool HasPickerFiles { get { return _pickerFiles.Count > 0; } }

        public VersionPickerItem PickerSelectedFile
        {
            get { return _pickerSelectedFile; }
            set
            {
                if (ReferenceEquals(_pickerSelectedFile, value))
                {
                    return;
                }

                _pickerSelectedFile = value;
                RaisePropertyChanged("PickerSelectedFile");
                ConfirmVersionPickerCommand.RaiseCanExecuteChanged();
            }
        }

        public string VersionPickerTitle { get { return L.ContentUi.VersionPickerTitle; } }

        // 整合包版本自选：先开弹窗再列文件，加载期间显示动画；只有一个文件时直接装
        private async Task OpenVersionPickerAsync(IContentProvider provider, SearchHit hit)
        {
            _pickerHit = hit;
            PickerFiles = new List<VersionPickerItem>();
            PickerSelectedFile = null;
            PickerErrorText = string.Empty;
            IsPickerLoading = true;
            IsVersionPickerDialogOpen = true;

            List<ProjectFileEntry> files;
            try
            {
                files = await provider.ListFilesAsync(
                    hit.ProjectId, string.Empty, VersionLoader.Vanilla, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                RunOnUi(() =>
                {
                    IsPickerLoading = false;
                    PickerErrorText = ex.Message;
                });
                return;
            }

            RunOnUi(() =>
            {
                IsPickerLoading = false;
                if (files == null || files.Count == 0)
                {
                    PickerErrorText = L.ContentUi.NoCompatibleFile;
                    return;
                }

                if (files.Count == 1)
                {
                    IsVersionPickerDialogOpen = false;
                    Task pending = InstallPickedVersion(hit, files[0]);
                    return;
                }

                var items = new List<VersionPickerItem>(files.Count);
                for (int i = 0; i < files.Count; i++)
                {
                    items.Add(new VersionPickerItem(files[i]));
                }

                PickerFiles = items;
                PickerSelectedFile = items[0];
            });
        }

        public async Task ConfirmVersionPickerAsync()
        {
            VersionPickerItem selected = PickerSelectedFile;
            SearchHit hit = _pickerHit;
            if (selected == null || IsPickerLoading || hit == null)
            {
                return;
            }

            IsVersionPickerDialogOpen = false;
            await InstallPickedVersion(hit, selected.Entry).ConfigureAwait(false);
        }

        public void CancelVersionPicker()
        {
            IsVersionPickerDialogOpen = false;
            _pickerHit = null;
        }

        private async Task InstallPickedVersion(SearchHit hit, ProjectFileEntry file)
        {
            if (ToastRequested != null)
            {
                ToastRequested(string.Format(L.ContentUi.InstallAddedToast, hit.Name));
            }

            if (OpenTaskDrawerRequested != null)
            {
                OpenTaskDrawerRequested();
            }

            await InstallAsync(file).ConfigureAwait(false);
        }

        public bool IsImporting
        {
            get { return _isImporting; }
            private set
            {
                if (_isImporting == value)
                {
                    return;
                }

                _isImporting = value;
                RaisePropertyChanged("IsImporting");
                ImportModpackCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsExporting
        {
            get { return _isExporting; }
            private set
            {
                if (_isExporting == value)
                {
                    return;
                }

                _isExporting = value;
                RaisePropertyChanged("IsExporting");
                ExportModpackCommand.RaiseCanExecuteChanged();
            }
        }

        public string OperationProgress
        {
            get { return _operationProgress; }
            private set
            {
                string next = value ?? string.Empty;
                if (_operationProgress == next)
                {
                    return;
                }

                _operationProgress = next;
                RaisePropertyChanged("OperationProgress");
            }
        }

        public string ExportName
        {
            get { return _exportName; }
            set
            {
                string next = value ?? string.Empty;
                if (_exportName == next)
                {
                    return;
                }

                _exportName = next;
                RaisePropertyChanged("ExportName");
            }
        }

        public string ExportVersion
        {
            get { return _exportVersion; }
            set
            {
                string next = value ?? string.Empty;
                if (_exportVersion == next)
                {
                    return;
                }

                _exportVersion = next;
                RaisePropertyChanged("ExportVersion");
            }
        }

        public string ExportSummary
        {
            get { return _exportSummary; }
            set
            {
                string next = value ?? string.Empty;
                if (_exportSummary == next)
                {
                    return;
                }

                _exportSummary = next;
                RaisePropertyChanged("ExportSummary");
            }
        }

        public Task InstallSelectedAsync()
        {
            return InstallAsync(SelectedFile);
        }

        // 任务标题用项目名而不是包内文件名；列表安装与详情页安装都先更新了 SelectedResult
        private string ResolveInstallDisplayName(ProjectFileEntry file)
        {
            if (SelectedResult != null && !string.IsNullOrEmpty(SelectedResult.Name))
            {
                return SelectedResult.Name;
            }

            return file.DisplayName ?? file.FileName;
        }

        private void StartInstallTask(ProjectFileEntry file, ContentInstallRequest request, string displayName)
        {
            IsInstalling = true;
            InstallPercent = 0;
            OperationProgress = string.Empty;
            TaskWorkContext taskContext = null;
            var progress = new Progress<double>(ratio =>
            {
                int percent = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100);
                RunOnUi(() => InstallPercent = percent);
                if (taskContext != null)
                {
                    taskContext.ReportProgress(percent);
                }
            });
            string title = string.Format(L.Tasks.InstallContentFormat, displayName);
            _tasks.Start(title, async context =>
            {
                taskContext = context;
                try
                {
                    await _installer.InstallAsync(request, progress, context.CancellationToken, context.Checkpoint).ConfigureAwait(false);
                    RunOnUi(() =>
                    {
                        InstallPercent = 100;
                        SetStatus(StatusKind.InstallSucceeded, displayName);
                        IsInstalling = false;
                        try
                        {
                            RefreshLocalContent();
                        }
                        catch (Exception)
                        {
                        }
                    });
                }
                catch (OperationCanceledException)
                {
                    RunOnUi(() =>
                    {
                        SetStatus(StatusKind.Cancelled);
                        IsInstalling = false;
                    });
                    throw;
                }
                catch (Exception ex)
                {
                    RunOnUi(() =>
                    {
                        SetStatus(StatusKind.InstallFailed);
                        IsInstalling = false;
                        var ignored = ShowError(ex.Message);
                    });
                    throw;
                }
            }, L.ContentUi.Installing);
        }

        public async Task InstallAsync(ProjectFileEntry file)
        {
            if (IsInstalling)
            {
                return;
            }

            bool isModpack = ProjectType == ContentProjectType.Modpack;
            // 整合包分区忽略 SelectedTarget（该分区目标选择器隐藏，自动选中的实例用户不可见）；
            // 装入哪个实例由 Core 按清单决定：同名兼容直接导入，否则新建
            ContentTarget target = isModpack ? null : SelectedTarget;
            if (target == null && !isModpack)
            {
                await ShowError(L.ContentUi.SelectTarget).ConfigureAwait(false);
                return;
            }

            if (file == null)
            {
                await ShowError(L.ContentUi.SelectFile).ConfigureAwait(false);
                return;
            }

            ContentWorld world = SelectedWorld;
            if (ProjectType == ContentProjectType.DataPack && world == null)
            {
                await ShowError(L.ContentUi.SelectWorld).ConfigureAwait(false);
                return;
            }

            var request = new ContentInstallRequest
            {
                File = file,
                Type = ProjectType,
                // 整合包由 Core 按清单包名命名/选择实例
                VersionId = target != null ? target.Id : null,
                Loader = target != null ? target.Loader : VersionLoader.Vanilla,
                WorldDirectory = ProjectType == ContentProjectType.DataPack ? world.DirectoryPath : null,
                CreateInstanceIfMissing = isModpack,
            };
            string displayName = ResolveInstallDisplayName(file);
            if (_tasks != null)
            {
                StartInstallTask(file, request, displayName);
                return;
            }

            IsInstalling = true;
            InstallPercent = 0;
            OperationProgress = string.Empty;
            var cts = new CancellationTokenSource();
            _installCts = cts;
            var progress = new Progress<double>(delegate(double ratio)
            {
                InstallPercent = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100);
            });

            try
            {
                await _installer.InstallAsync(request, progress, cts.Token).ConfigureAwait(false);
                InstallPercent = 100;
                SetStatus(StatusKind.InstallSucceeded, displayName);
                try
                {
                    RefreshLocalContent();
                }
                catch (Exception)
                {
                }
            }
            catch (OperationCanceledException)
            {
                SetStatus(StatusKind.Cancelled);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.InstallFailed);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                if (ReferenceEquals(_installCts, cts))
                {
                    _installCts = null;
                }

                cts.Dispose();
                IsInstalling = false;
            }
        }

        public async Task ImportModpackAsync()
        {
            if (IsImporting)
            {
                return;
            }

            string packPath = await _filePicker.PickFileAsync(L.ContentUi.ModpackFileFilter).ConfigureAwait(false);
            if (string.IsNullOrEmpty(packPath))
            {
                return;
            }

            await ImportModpackFromPathAsync(packPath).ConfigureAwait(false);
        }

        public void OpenImportDialog()
        {
            ImportPackPath = string.Empty;
            HasImportPathError = false;
            IsImportDialogOpen = true;
        }

        public void CloseImportDialog()
        {
            IsImportDialogOpen = false;
        }

        public async Task ConfirmImportAsync()
        {
            string packPath = ImportPackPath == null ? string.Empty : ImportPackPath.Trim();
            if (packPath.Length == 0)
            {
                HasImportPathError = true;
                if (WarningToastRequested != null)
                {
                    WarningToastRequested(L.ContentUi.ImportPathRequired);
                }

                return;
            }

            IsImportDialogOpen = false;
            if (ToastRequested != null)
            {
                ToastRequested(L.ContentUi.ImportAddedToast);
            }

            if (OpenTaskDrawerRequested != null)
            {
                OpenTaskDrawerRequested();
            }

            await ImportModpackFromPathAsync(packPath).ConfigureAwait(false);
        }

        private async Task ImportModpackFromPathAsync(string packPath)
        {
            ContentTarget target = SelectedTarget;
            if (target == null)
            {
                await ShowError(L.ContentUi.SelectTarget).ConfigureAwait(false);
                return;
            }

            IsImporting = true;
            OperationProgress = string.Empty;
            var progress = new Progress<string>(value => OperationProgress = value);
            try
            {
                ImportedPack result = await _modpacks.ImportAsync(packPath, target.Id, progress, CancellationToken.None).ConfigureAwait(false);
                string name = result == null || string.IsNullOrEmpty(result.Name) ? target.Id : result.Name;
                SetStatus(StatusKind.ImportSucceeded, name);
                RefreshLocalContent();
            }
            catch (OperationCanceledException)
            {
                SetStatus(StatusKind.Cancelled);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.ImportFailed);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                IsImporting = false;
            }
        }

        public async Task ExportModpackAsync()
        {
            if (IsExporting)
            {
                return;
            }

            ContentTarget target = SelectedTarget;
            if (target == null)
            {
                await ShowError(L.ContentUi.SelectTarget).ConfigureAwait(false);
                return;
            }

            string defaultName = string.IsNullOrWhiteSpace(ExportName) ? target.Id : ExportName.Trim();
            string outputPath = await _filePicker.SaveFileAsync(defaultName + ".mrpack").ConfigureAwait(false);
            if (string.IsNullOrEmpty(outputPath))
            {
                return;
            }

            IsExporting = true;
            OperationProgress = string.Empty;
            var progress = new Progress<string>(value => OperationProgress = value);
            var info = new ModpackInfo
            {
                Name = ExportName,
                Version = ExportVersion,
                Summary = ExportSummary,
                McVersion = target.McVersion,
                Loader = target.Loader,
            };
            try
            {
                MrpackExportResult result = await _modpacks.ExportAsync(target.Id, info, outputPath, progress, CancellationToken.None).ConfigureAwait(false);
                SetStatus(StatusKind.ExportSucceeded, result == null ? outputPath : result.OutputPath);
            }
            catch (OperationCanceledException)
            {
                SetStatus(StatusKind.Cancelled);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.ExportFailed);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                IsExporting = false;
            }
        }

        public async Task RefreshTargetsAsync()
        {
            try
            {
                RefreshTargets();
                SetStatus(StatusKind.Ready);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.LocalOperationFailed);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        public async Task RefreshLocalContentAsync()
        {
            try
            {
                RefreshLocalContent();
                SetStatus(StatusKind.Ready);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.LocalOperationFailed);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        public async Task SetLocalEnabledAsync(LocalModItem item, bool enabled)
        {
            if (item == null)
            {
                return;
            }

            try
            {
                _localService.SetEnabled(item, enabled);
                RefreshLocalContent();
                SetStatus(StatusKind.Ready);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.LocalOperationFailed);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        public async Task DeleteLocalAsync(LocalModItem item)
        {
            if (item == null)
            {
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(
                L.ContentUi.DeleteTitle,
                string.Format(L.ContentUi.DeleteConfirm, item.DisplayName ?? item.FileName)).ConfigureAwait(false);
            if (!confirmed)
            {
                return;
            }

            try
            {
                _localService.Delete(item);
                RefreshLocalContent();
                SetStatus(StatusKind.Ready);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.LocalOperationFailed);
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        public async Task OpenLocalDialogAsync()
        {
            await RefreshLocalContentAsync().ConfigureAwait(false);
            IsLocalDialogOpen = true;
        }

        public void CloseLocalDialog()
        {
            IsLocalDialogOpen = false;
        }

        private Task ToggleLocalAsync(object parameter)
        {
            var item = parameter as LocalModItem;
            return item == null ? Task.CompletedTask : SetLocalEnabledAsync(item, !item.Enabled);
        }

        private void RefreshLocalContent()
        {
            if (!SupportsLocalContent || _selectedTarget == null)
            {
                LocalItems = new List<LocalModItem>();
                return;
            }

            string worldDirectory = ProjectType == ContentProjectType.DataPack && _selectedWorld != null
                ? _selectedWorld.DirectoryPath
                : null;
            if (ProjectType == ContentProjectType.DataPack && worldDirectory == null)
            {
                LocalItems = new List<LocalModItem>();
                return;
            }

            string directory = _targetService.GetLocalDirectory(ProjectType, _selectedTarget.Id, _selectedTarget.Loader, worldDirectory);
            LocalItems = string.IsNullOrEmpty(directory)
                ? new List<LocalModItem>()
                : _localService.Scan(directory) ?? new List<LocalModItem>();
        }

        private void CancelInstall()
        {
            CancelToken(_installCts);
        }

        private void OpenProjectWebsite()
        {
            if (_shell != null && Details != null && !string.IsNullOrEmpty(Details.WebUrl))
            {
                _shell.OpenUrl(Details.WebUrl);
            }
        }

        private void OpenMcmodWebsite()
        {
            if (_shell != null && McmodIntro != null && !string.IsNullOrEmpty(McmodIntro.Url))
            {
                _shell.OpenUrl(McmodIntro.Url);
            }
        }
    }
}
