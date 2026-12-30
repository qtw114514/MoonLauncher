using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;

namespace MoonLauncher.ViewModels.Content
{
    public sealed partial class ContentViewModel
    {
        private const int MaxAutoInstallAttempts = 3;

        private bool _isImporting;
        private bool _isImportDialogOpen;
        private string _importPackPath = string.Empty;
        private bool _hasImportPathError;
        private bool _importIntoSelectedInstance;
        private bool _isExporting;
        private string _operationProgress = string.Empty;
        private string _exportName = string.Empty;
        private string _exportVersion = "1.0.0";
        private string _exportSummary = string.Empty;
        private readonly Dictionary<string, int> _installTaskProgress = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _installTaskIds = new HashSet<string>(StringComparer.Ordinal);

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

        private string ResolveInstallDisplayName(ProjectFileEntry file)
        {
            if (SelectedResult != null && !string.IsNullOrEmpty(SelectedResult.Name))
            {
                return SelectedResult.Name;
            }

            return file.DisplayName ?? file.FileName;
        }

        private void StartInstallTask(ProjectFileEntry file, ContentInstallRequest request, string displayName, string targetKey)
        {
            OperationProgress = string.Empty;
            TaskWorkContext taskContext = null;
            IProgress<double> progress = new InlineProgress<double>(ratio =>
            {
                int percent = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100);
                if (taskContext != null)
                {
                    string taskId = taskContext.TaskId;
                    RunOnUi(() => UpdateInstallTaskProgress(taskId, percent));
                }
            });
            IProgress<ContentDownloadProgress> detailedProgress = new InlineProgress<ContentDownloadProgress>(p =>
            {
                if (taskContext != null)
                {
                    string taskId = taskContext.TaskId;
                    taskContext.ReportProgress(
                        p.Ratio * 100,
                        p.SpeedBytesPerSecond,
                        L.ContentUi.Installing,
                        p.ReceivedBytes,
                        p.TotalBytes,
                        p.SourceName);
                    RunOnUi(() => UpdateInstallTaskProgress(taskId, (int)Math.Round(p.Ratio * 100)));
                }
            });
            string title = string.Format(L.Tasks.InstallContentFormat, displayName);
            int targetOwned = 1;
            int activeAttempt = 1;
            Action<int> releaseAttempt = attempt =>
            {
                if (Volatile.Read(ref activeAttempt) == attempt && Interlocked.Exchange(ref targetOwned, 0) == 1)
                {
                    EndInstall(targetKey);
                }
            };
            try
            {
                string taskId = _tasks.Start(title, async context =>
                {
                    taskContext = context;
                    int attempt = context.Attempt;
                    if (attempt > 1)
                    {
                        Interlocked.Exchange(ref activeAttempt, attempt);
                        if (Interlocked.CompareExchange(ref targetOwned, 1, 0) == 0 && !TryBeginInstall(targetKey))
                        {
                            Interlocked.Exchange(ref targetOwned, 0);
                            throw new InvalidOperationException(L.Tasks.DuplicateTarget);
                        }

                        TrackInstallTask(context.TaskId, targetKey, () => releaseAttempt(attempt));
                    }

                    try
                    {
                        string installedPath = await InstallWithAutoRetryAsync(
                            request,
                            progress,
                            detailedProgress,
                            nextAttempt => context.ReportProgress(
                                0,
                                0,
                                string.Format(L.ContentUi.AutoRetrying, nextAttempt, MaxAutoInstallAttempts),
                                0,
                                0,
                                string.Empty),
                            context.CancellationToken,
                            context.Checkpoint).ConfigureAwait(false);
                        string installedId = string.IsNullOrEmpty(installedPath) ? request.VersionId : new DirectoryInfo(installedPath).Name;
                        RunOnUi(() =>
                        {
                            UpdateInstallTaskProgress(context.TaskId, 100);
                            SetInstallSuccessStatus(request, installedPath, displayName);
                            try
                            {
                                if (request.Type == ContentProjectType.Modpack)
                                {
                                    HandleModpackInstalled(installedId);
                                }
                                else
                                {
                                    RefreshLocalContent();
                                }
                            }
                            catch (Exception)
                            {
                            }
                        });
                    }
                    catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                    {
                        RunOnUi(() => SetStatus(StatusKind.Cancelled));
                        throw;
                    }
                    catch (ModpackNameConflictException conflict)
                    {
                        RunOnUi(() =>
                        {
                            SetStatus(StatusKind.InstallFailed);
                            ShowModpackNameConflict(conflict.RequestedName, conflict.Message);
                        });
                        throw;
                    }
                    catch (Exception ex)
                    {
                        RunOnUi(() =>
                        {
                            SetStatus(StatusKind.InstallFailed);
                            var ignored = ShowInstallErrorAsync(ex);
                        });
                        throw;
                    }
                }, L.ContentUi.Installing);
                lock (_installGate)
                {
                    _installTaskIds.Add(taskId);
                }

                TrackInstallTask(taskId, targetKey, () => releaseAttempt(1));
            }
            catch
            {
                EndInstall(targetKey);
                throw;
            }
        }

        private string InstallTargetKey(ContentInstallRequest request, ContentTarget target)
        {
            string fileName = request == null || request.File == null ? null : request.File.FileName;
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            if (target == null)
            {
                return "modpack\n" + fileName;
            }

            string directory = _targetService.GetLocalDirectory(request.Type, request.VersionId, request.Loader, request.WorldDirectory);
            return Path.GetFullPath(Path.Combine(directory, fileName));
        }

        private string InstallTargetKey(ProjectFileEntry file, ContentTarget target)
        {
            if (file == null || string.IsNullOrWhiteSpace(file.FileName))
            {
                return string.Empty;
            }

            if (target == null)
            {
                return "modpack\n" + file.FileName;
            }

            var request = new ContentInstallRequest
            {
                File = file,
                Type = ProjectType,
                VersionId = target.Id,
                Loader = target.Loader,
                WorldDirectory = ProjectType == ContentProjectType.DataPack && SelectedWorld != null ? SelectedWorld.DirectoryPath : null,
            };
            return InstallTargetKey(request, target);
        }

        private bool CanInstallTarget(ProjectFileEntry file)
        {
            if (file == null || string.IsNullOrWhiteSpace(file.FileName))
            {
                return false;
            }

            ContentTarget target = ProjectType == ContentProjectType.Modpack ? null : SelectedTarget;
            if (target == null && ProjectType != ContentProjectType.Modpack)
            {
                return false;
            }

            if (target != null && !ContentCompatibility.IsFileCompatible(file, ProjectType, target.McVersion, target.Loader))
            {
                return false;
            }

            string targetKey = InstallTargetKey(file, target);
            lock (_installGate)
            {
                return !_installTargets.Contains(targetKey);
            }
        }

        private bool TryBeginInstall(string targetKey)
        {
            bool first;
            lock (_installGate)
            {
                if (!_installTargets.Add(targetKey))
                {
                    return false;
                }

                first = _installTargets.Count == 1;
                if (first)
                {
                    _installTaskProgress.Clear();
                }
            }

            if (first)
            {
                InstallPercent = 0;
            }

            IsInstalling = true;
            return true;
        }

        private void UpdateInstallTaskProgress(string taskId, int percent)
        {
            int aggregate;
            lock (_installGate)
            {
                _installTaskProgress[taskId] = percent;
                int total = 0;
                foreach (int value in _installTaskProgress.Values)
                {
                    total += value;
                }

                aggregate = total / _installTaskProgress.Count;
            }

            InstallPercent = aggregate;
        }

        private void EndInstall(string targetKey)
        {
            bool removed;
            bool active;
            lock (_installGate)
            {
                removed = _installTargets.Remove(targetKey);
                active = _installTargets.Count > 0;
            }

            if (removed)
            {
                IsInstalling = active;
            }
        }

        private void TrackInstallTask(string taskId, string targetKey, Action release)
        {
            EventHandler handler = null;
            handler = (sender, args) => RunOnUi(() =>
            {
                TaskSnapshot snapshot = null;
                foreach (TaskSnapshot task in _tasks.GetTasks())
                {
                    if (task.Id == taskId)
                    {
                        snapshot = task;
                        break;
                    }
                }

                lock (_installGate)
                {
                    if (snapshot != null && snapshot.IsActive)
                    {
                        _installTaskIds.Add(taskId);
                        return;
                    }

                    _installTaskIds.Remove(taskId);
                }

                release();
                if (snapshot == null || !snapshot.IsActive)
                {
                    _tasks.Changed -= handler;
                }
            });
            _tasks.Changed += handler;
            handler(this, EventArgs.Empty);
        }

        private async Task<string> InstallWithAutoRetryAsync(
            ContentInstallRequest request,
            IProgress<double> progress,
            IProgress<ContentDownloadProgress> detailedProgress,
            Action<int> retrying,
            CancellationToken cancellationToken,
            Action checkpoint)
        {
            for (int attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (checkpoint != null)
                {
                    checkpoint();
                }

                try
                {
                    return await _installer.InstallAsync(request, progress, cancellationToken, checkpoint, detailedProgress).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (attempt < MaxAutoInstallAttempts && IsTransientInstallError(ex))
                {
                    if (retrying != null)
                    {
                        retrying(attempt + 1);
                    }

                    await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private static bool IsTransientInstallError(Exception error)
        {
            if (error is ModpackNameConflictException)
            {
                return false;
            }
            for (Exception current = error; current != null; current = current.InnerException)
            {
                var status = current as HttpStatusException;
                if (status != null && status.Status >= 400 && status.Status < 500 && status.Status != 408 && status.Status != 429)
                {
                    return false;
                }
            }

            return true;
        }

        private Task ShowInstallErrorAsync(Exception error)
        {
            return _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, DescribeError(error));
        }

        private static string DescribeError(Exception error)
        {
            string message = error == null ? string.Empty : error.Message ?? string.Empty;
            string root = null;
            for (Exception inner = error == null ? null : error.InnerException; inner != null; inner = inner.InnerException)
            {
                if (!string.IsNullOrWhiteSpace(inner.Message))
                {
                    root = inner.Message;
                }
            }

            return string.IsNullOrEmpty(root) || root == message ? message : message + "（" + root + "）";
        }

        public async Task InstallAsync(ProjectFileEntry file)
        {
            bool isModpack = ProjectType == ContentProjectType.Modpack;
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

            if (!isModpack && target != null && !ContentCompatibility.IsFileCompatible(file, ProjectType, target.McVersion, target.Loader))
            {
                await ShowError(L.Content.Mod.Incompatible).ConfigureAwait(false);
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
                VersionId = target != null ? target.Id : null,
                Loader = target != null ? target.Loader : VersionLoader.Vanilla,
                WorldDirectory = ProjectType == ContentProjectType.DataPack ? world.DirectoryPath : null,
                InstanceName = isModpack && !string.IsNullOrWhiteSpace(InstallModpackName) ? InstallModpackName.Trim() : null,
                CreateInstanceIfMissing = isModpack,
                IconPng = isModpack ? await ResolveInstallIconPngAsync().ConfigureAwait(false) : null,
            };
            string displayName = ResolveInstallDisplayName(file);
            string targetKey = InstallTargetKey(request, target);
            if (!TryBeginInstall(targetKey))
            {
                await ShowError(L.Tasks.DuplicateTarget).ConfigureAwait(false);
                return;
            }

            if (_tasks != null)
            {
                StartInstallTask(file, request, displayName, targetKey);
                return;
            }

            InstallPercent = 0;
            OperationProgress = string.Empty;
            var cts = new CancellationTokenSource();
            _installCts = cts;
            var progress = new Progress<double>(delegate(double ratio)
            {
                int percent = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100);
                RunOnUi(() => InstallPercent = percent);
            });

            try
            {
                string installedPath = await InstallWithAutoRetryAsync(request, progress, null, null, cts.Token, null).ConfigureAwait(false);
                string installedId = string.IsNullOrEmpty(installedPath) ? request.VersionId : new DirectoryInfo(installedPath).Name;
                RunOnUi(() =>
                {
                    InstallPercent = 100;
                    SetInstallSuccessStatus(request, installedPath, displayName);
                    try
                    {
                        if (request.Type == ContentProjectType.Modpack)
                        {
                            HandleModpackInstalled(installedId);
                        }
                        else
                        {
                            RefreshLocalContent();
                        }
                    }
                    catch (Exception)
                    {
                    }
                });
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                RunOnUi(() => SetStatus(StatusKind.Cancelled));
            }
            catch (ModpackNameConflictException conflict)
            {
                RunOnUi(() =>
                {
                    SetStatus(StatusKind.InstallFailed);
                    ShowModpackNameConflict(conflict.RequestedName, conflict.Message);
                });
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetStatus(StatusKind.InstallFailed));
                await ShowInstallErrorAsync(ex).ConfigureAwait(false);
            }
            finally
            {
                if (ReferenceEquals(_installCts, cts))
                {
                    _installCts = null;
                    RunOnUi(() => EndInstall(targetKey));
                }

                cts.Dispose();
            }
        }

        private void SetInstallSuccessStatus(ContentInstallRequest request, string installedPath, string displayName)
        {
            if (request != null && request.Type == ContentProjectType.World && !string.IsNullOrEmpty(installedPath))
            {
                string levelName = _targetService.GetWorldLevelName(installedPath);
                if (string.IsNullOrEmpty(levelName))
                {
                    levelName = displayName;
                }

                SetStatus(
                    StatusKind.WorldInstallSucceeded,
                    string.Format(L.ContentUi.WorldInstallSuccess, levelName, installedPath));
                return;
            }

            SetStatus(StatusKind.InstallSucceeded, displayName);
        }

        private void HandleModpackInstalled(string versionId)
        {
            if (!IsModpackSection)
            {
                return;
            }

            RefreshTargets();
            _selectedGameVersion = _gameVersions[0];
            RaisePropertyChanged("SelectedGameVersion");
            if (string.IsNullOrEmpty(versionId))
            {
                return;
            }

            for (int i = 0; i < Targets.Count; i++)
            {
                if (string.Equals(Targets[i].Id, versionId, StringComparison.Ordinal))
                {
                    SelectedTarget = Targets[i];
                    break;
                }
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
            PackMcRefreshLabels();
            ImportPackPath = string.Empty;
            SetImportNameDefault(string.Empty);
            ImportDetectedVersionText = string.Empty;
            HasImportNameConflict = false;
            ImportNameConflictText = string.Empty;
            HasImportPathError = false;
            ImportIntoSelectedInstance = false;
            RaisePropertyChanged("CanImportIntoSelectedInstance");
            IsImportDialogOpen = true;
        }

        public async Task BrowseImportPathAsync()
        {
            string packPath = await _filePicker.PickFileAsync(L.ContentUi.ModpackFileFilter).ConfigureAwait(false);
            if (string.IsNullOrEmpty(packPath))
            {
                return;
            }

            RunOnUi(() => ImportPackPath = packPath);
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
            if (ImportIntoSelectedInstance && SelectedTarget != null)
            {
                await ImportModpackIntoTargetAsync(packPath, SelectedTarget.Id).ConfigureAwait(false);
                return;
            }

            await ImportModpackFromPathAsync(packPath, ImportInstanceName == null ? null : ImportInstanceName.Trim()).ConfigureAwait(false);
        }

        private async Task ImportModpackFromPathAsync(string packPath, string preferredName = null)
        {
            if (IsImporting)
            {
                return;
            }

            string targetKey = "modpack-import\n" + Path.GetFullPath(packPath);
            if (!TryBeginInstall(targetKey))
            {
                await ShowError(L.Tasks.DuplicateTarget).ConfigureAwait(false);
                return;
            }

            string title = string.Format(L.Tasks.InstallContentFormat, Path.GetFileNameWithoutExtension(packPath));
            if (_tasks != null)
            {
                try
                {
                    string taskId = _tasks.Start(title, async context =>
                    {
                        try
                        {
                            ImportedPack imported = await _modpacks.ImportAsNewInstanceAsync(
                                packPath,
                                preferredName,
                                new InlineProgress<double>(ratio =>
                                {
                                    int percent = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100);
                                    context.ReportProgress(percent, 0, L.ContentUi.Installing, 0, 0, string.Empty);
                                    RunOnUi(() => UpdateInstallTaskProgress(context.TaskId, percent));
                                }),
                                context.CancellationToken,
                                context.Checkpoint).ConfigureAwait(false);
                            RunOnUi(() =>
                            {
                                UpdateInstallTaskProgress(context.TaskId, 100);
                                SetStatus(StatusKind.ImportSucceeded, string.IsNullOrEmpty(imported.Name) ? imported.VersionId : imported.Name);
                                HandleModpackInstalled(imported.VersionId);
                            });
                        }
                        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                        {
                            RunOnUi(() => SetStatus(StatusKind.Cancelled));
                            throw;
                        }
                        catch (ModpackNameConflictException conflict)
                        {
                            RunOnUi(() =>
                            {
                                SetStatus(StatusKind.ImportFailed);
                                ShowImportNameConflict(packPath, conflict.Message);
                            });
                            throw;
                        }
                        catch (Exception ex)
                        {
                            RunOnUi(() =>
                            {
                                SetStatus(StatusKind.ImportFailed);
                                var ignored = ShowError(DescribeImportError(ex));
                            });
                            throw;
                        }
                    }, L.ContentUi.Installing);
                    lock (_installGate)
                    {
                        _installTaskIds.Add(taskId);
                    }

                    TrackInstallTask(taskId, targetKey, () => EndInstall(targetKey));
                    if (ToastRequested != null)
                    {
                        ToastRequested(L.ContentUi.ImportAddedToast);
                    }

                    if (OpenTaskDrawerRequested != null)
                    {
                        OpenTaskDrawerRequested();
                    }
                }
                catch
                {
                    EndInstall(targetKey);
                    throw;
                }

                return;
            }

            IsImporting = true;
            InstallPercent = 0;
            OperationProgress = string.Empty;
            var cts = new CancellationTokenSource();
            _installCts = cts;
            try
            {
                ImportedPack result = await _modpacks.ImportAsNewInstanceAsync(
                    packPath,
                    preferredName,
                    new InlineProgress<double>(ratio => RunOnUi(() => InstallPercent = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100))),
                    cts.Token).ConfigureAwait(false);
                SetStatus(StatusKind.ImportSucceeded, string.IsNullOrEmpty(result.Name) ? result.VersionId : result.Name);
                HandleModpackInstalled(result.VersionId);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                SetStatus(StatusKind.Cancelled);
            }
            catch (ModpackNameConflictException conflict)
            {
                SetStatus(StatusKind.ImportFailed);
                ShowImportNameConflict(packPath, conflict.Message);
            }
            catch (Exception ex)
            {
                SetStatus(StatusKind.ImportFailed);
                await ShowError(DescribeImportError(ex)).ConfigureAwait(false);
            }
            finally
            {
                if (ReferenceEquals(_installCts, cts))
                {
                    _installCts = null;
                    RunOnUi(() =>
                    {
                        IsImporting = false;
                        EndInstall(targetKey);
                    });
                }

                cts.Dispose();
            }
        }

        private async Task ImportModpackIntoTargetAsync(string packPath, string targetId)
        {
            if (IsImporting)
            {
                return;
            }

            RunOnUi(() =>
            {
                IsImporting = true;
                OperationProgress = string.Empty;
            });
            var progress = new Progress<string>(value => RunOnUi(() => OperationProgress = value));
            try
            {
                ImportedPack result = await _modpacks.ImportAsync(packPath, targetId, progress, CancellationToken.None).ConfigureAwait(false);
                string name = result == null || string.IsNullOrEmpty(result.Name) ? targetId : result.Name;
                RunOnUi(() =>
                {
                    SetStatus(StatusKind.ImportSucceeded, name);
                    HandleModpackInstalled(targetId);
                });
            }
            catch (OperationCanceledException)
            {
                RunOnUi(() => SetStatus(StatusKind.Cancelled));
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetStatus(StatusKind.ImportFailed));
                await ShowError(DescribeImportError(ex)).ConfigureAwait(false);
            }
            finally
            {
                RunOnUi(() => IsImporting = false);
            }
        }

        private static string DescribeImportError(Exception ex)
        {
            return ex is InvalidDataException || ex is FormatException ? L.Content.Pack.Invalid : ex.Message;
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

            RunOnUi(() =>
            {
                IsExporting = true;
                OperationProgress = string.Empty;
            });
            var progress = new Progress<string>(value => RunOnUi(() => OperationProgress = value));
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
                RunOnUi(() => SetStatus(StatusKind.ExportSucceeded, result == null ? outputPath : result.OutputPath));
            }
            catch (OperationCanceledException)
            {
                RunOnUi(() => SetStatus(StatusKind.Cancelled));
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetStatus(StatusKind.ExportFailed));
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                RunOnUi(() => IsExporting = false);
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
                RunOnUi(() =>
                {
                    RefreshLocalContent();
                    SetStatus(StatusKind.Ready);
                });
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetStatus(StatusKind.LocalOperationFailed));
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        public async Task OpenLocalDialogAsync()
        {
            await RefreshLocalContentAsync().ConfigureAwait(false);
            RunOnUi(() => IsLocalDialogOpen = true);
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
            if (_tasks != null)
            {
                var taskIds = new List<string>();
                lock (_installGate)
                {
                    foreach (string taskId in _installTaskIds)
                    {
                        taskIds.Add(taskId);
                    }
                }

                for (int i = 0; i < taskIds.Count; i++)
                {
                    _tasks.Cancel(taskIds[i]);
                }
            }

            CancelToken(_installCts);
        }

        private void OpenProjectWebsite()
        {
            if (Details != null)
            {
                OpenSafeLink(Details.WebUrl);
            }
        }

        private void OpenMcmodWebsite()
        {
            if (McmodIntro != null)
            {
                OpenSafeLink(McmodIntro.Url);
            }
        }

        private void ToggleDetailsBody()
        {
            IsDetailsBodyExpanded = !IsDetailsBodyExpanded;
        }

        private void OpenSafeLink(string url)
        {
            if (_shell == null || string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            Uri parsed;
            if (Uri.TryCreate(url.Trim(), UriKind.Absolute, out parsed)
                && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
            {
                _shell.OpenUrl(parsed.AbsoluteUri);
            }
        }

        private sealed class InlineProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;

            public InlineProgress(Action<T> handler)
            {
                _handler = handler;
            }

            public void Report(T value)
            {
                _handler(value);
            }
        }
    }
}
