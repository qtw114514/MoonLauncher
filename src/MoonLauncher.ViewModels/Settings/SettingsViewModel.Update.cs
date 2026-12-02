using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private bool _autoCheckUpdates;
        private UpdateCheckResult _updateResult;
        private UpdateStatusKind _updateStatusKind;
        private string _updateVersion;
        private string _updateError;
        private bool _isApplyingUpdate;

        public bool AutoCheckUpdates
        {
            get { return _autoCheckUpdates; }
            set
            {
                if (_autoCheckUpdates == value)
                {
                    return;
                }

                _autoCheckUpdates = value;
                RaisePropertyChanged("AutoCheckUpdates");
                RaisePropertyChanged("CheckUpdatesOnStartup");
                _settings.Set("updates.autoCheck", value);
            }
        }

        public bool CheckUpdatesOnStartup
        {
            get { return AutoCheckUpdates; }
            set { AutoCheckUpdates = value; }
        }

        public UpdateCheckResult UpdateResult
        {
            get { return _updateResult; }
            private set
            {
                _updateResult = value;
                RaisePropertyChanged("UpdateResult");
                if (ApplyUpdateCommand != null)
                {
                    ApplyUpdateCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public string UpdateStatusText
        {
            get
            {
                switch (_updateStatusKind)
                {
                    case UpdateStatusKind.Checking:
                        return L.SettingsUi.CheckingUpdates;
                    case UpdateStatusKind.Available:
                        return string.Format(L.SettingsUi.UpdateAvailableFormat, _updateVersion);
                    case UpdateStatusKind.Forced:
                        return string.Format(L.SettingsUi.UpdateForcedFormat, _updateVersion);
                    case UpdateStatusKind.Downloading:
                        return L.SettingsUi.UpdateDownloading;
                    case UpdateStatusKind.Ready:
                        return L.SettingsUi.UpdateReady;
                    case UpdateStatusKind.NoUpdate:
                        return L.SettingsUi.NoUpdateAvailable + " · v" + AppVersion;
                    case UpdateStatusKind.ApplyFailed:
                        return _updateError ?? L.Updates.DownloadValidationFailed;
                    case UpdateStatusKind.Failed:
                        return _updateError ?? L.SettingsUi.UpdateCheckFailed;
                    default:
                        return string.Format(L.SettingsUi.CurrentVersionFormat, "v" + AppVersion)
                            + " · " + L.SettingsUi.UpdateNotChecked;
                }
            }
        }

        public AsyncRelayCommand CheckUpdateCommand { get; private set; }

        public AsyncRelayCommand ApplyUpdateCommand { get; private set; }

        public string AutoCheckUpdatesLabel { get { return L.SettingsUi.AutoCheckUpdates; } }
        public string CheckUpdateText { get { return L.SettingsUi.CheckUpdate; } }
        public string ApplyUpdateText { get { return L.SettingsUi.ApplyUpdate; } }

        public async Task CheckUpdateAsync()
        {
            if (_updates == null)
            {
                return;
            }

            SetUpdateStatus(UpdateStatusKind.Checking, null);
            try
            {
                UpdateCheckResult result = await _updates.CheckForUpdateAsync().ConfigureAwait(false);
                if (result == null)
                {
                    SetUpdateStatus(UpdateStatusKind.Failed, null);
                    return;
                }

                RunOnUi(() => UpdateResult = result);
                if (result.HasUpdate)
                {
                    SetUpdateStatus(result.IsForced ? UpdateStatusKind.Forced : UpdateStatusKind.Available, null, result.Artifact.Version);
                }
                else
                {
                    SetUpdateStatus(UpdateStatusKind.NoUpdate, null);
                }
            }
            catch (Exception ex)
            {
                SetUpdateStatus(UpdateStatusKind.Failed, UpdateErrorMessage.Describe(ex));
            }
        }

        public async Task ApplyUpdateAsync()
        {
            UpdateCheckResult result = UpdateResult;
            if (_updates == null || result == null || !result.HasUpdate || _isApplyingUpdate)
            {
                return;
            }

            if (_tasks != null)
            {
                await ApplyUpdateTaskAsync(result).ConfigureAwait(false);
                return;
            }

            SetUpdateStatus(UpdateStatusKind.Downloading, null);
            try
            {
                bool applying = await _updates.DownloadAndApplyAsync(result, null, CancellationToken.None).ConfigureAwait(false);
                SetUpdateStatus(applying ? UpdateStatusKind.Ready : UpdateStatusKind.ApplyFailed, null);
            }
            catch (Exception ex)
            {
                SetUpdateStatus(UpdateStatusKind.ApplyFailed, UpdateErrorMessage.Describe(ex));
            }
        }

        private async Task ApplyUpdateTaskAsync(UpdateCheckResult result)
        {
            RunOnUi(() =>
            {
                _isApplyingUpdate = true;
                ApplyUpdateCommand.RaiseCanExecuteChanged();
            });
            SetUpdateStatus(UpdateStatusKind.Downloading, null);
            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            MoonLauncher.Core.Ui.Tasks.TaskWorkContext taskContext = null;
            var progress = new Progress<double>(ratio =>
            {
                if (taskContext != null)
                {
                    taskContext.ReportProgress(ratio * 100, 0, L.SettingsUi.UpdateDownloading);
                }
            });
            try
            {
                string version = result.Artifact == null ? string.Empty : result.Artifact.Version;
                string taskId = _tasks.Start(string.Format(L.Tasks.UpdateLauncherFormat, version), async context =>
                {
                    taskContext = context;
                    try
                    {
                        bool applying = await _updates.DownloadAndApplyAsync(result, progress, context.CancellationToken).ConfigureAwait(false);
                        SetUpdateStatus(applying ? UpdateStatusKind.Ready : UpdateStatusKind.ApplyFailed, null);
                    }
                    catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                    {
                        SetUpdateStatus(UpdateStatusKind.Available, null, version);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        SetUpdateStatus(UpdateStatusKind.ApplyFailed, UpdateErrorMessage.Describe(ex));
                        throw;
                    }
                    finally
                    {
                        finished.TrySetResult(true);
                    }
                }, L.SettingsUi.UpdateDownloading, false);
                EventHandler taskEnded = null;
                taskEnded = (sender, args) =>
                {
                    MoonLauncher.Core.Ui.Tasks.TaskSnapshot snapshot = null;
                    foreach (MoonLauncher.Core.Ui.Tasks.TaskSnapshot item in _tasks.GetTasks())
                    {
                        if (item.Id == taskId)
                        {
                            snapshot = item;
                            break;
                        }
                    }

                    if (snapshot != null && snapshot.IsActive)
                    {
                        RunOnUi(() =>
                        {
                            _isApplyingUpdate = true;
                            ApplyUpdateCommand.RaiseCanExecuteChanged();
                        });
                        return;
                    }

                    RunOnUi(() =>
                    {
                        _isApplyingUpdate = false;
                        ApplyUpdateCommand.RaiseCanExecuteChanged();
                    });
                    if (snapshot != null && snapshot.State == MoonLauncher.Core.Ui.Tasks.TaskState.Cancelled)
                    {
                        SetUpdateStatus(UpdateStatusKind.Available, null, version);
                    }

                    if (snapshot == null || snapshot.State == MoonLauncher.Core.Ui.Tasks.TaskState.Completed)
                    {
                        _tasks.Changed -= taskEnded;
                    }

                    finished.TrySetResult(true);
                };
                _tasks.Changed += taskEnded;
                taskEnded(this, EventArgs.Empty);
                await finished.Task.ConfigureAwait(false);
            }
            finally
            {
                RunOnUi(() =>
                {
                    _isApplyingUpdate = false;
                    ApplyUpdateCommand.RaiseCanExecuteChanged();
                });
            }
        }

        // Core 层 ConfigureAwait(false)，await 之后不在 UI 线程，状态变更经 RunOnUi 回去
        private void SetUpdateStatus(UpdateStatusKind kind, string error, string version = null)
        {
            RunOnUi(() =>
            {
                _updateStatusKind = kind;
                _updateError = error;
                if (version != null)
                {
                    _updateVersion = version;
                }

                RaisePropertyChanged("UpdateStatusText");
            });
        }

        private void InitializeUpdateSettings()
        {
            _autoCheckUpdates = _settings.GetBool("updates.autoCheck", true);
            CheckUpdateCommand = new AsyncRelayCommand(CheckUpdateAsync, () => _updates != null);
            ApplyUpdateCommand = new AsyncRelayCommand(ApplyUpdateAsync, () => !_isApplyingUpdate && _updates != null && UpdateResult != null && UpdateResult.HasUpdate);
        }

        private void RefreshUpdateLabels()
        {
            RaisePropertyChanged("AutoCheckUpdatesLabel");
            RaisePropertyChanged("CheckUpdateText");
            RaisePropertyChanged("ApplyUpdateText");
            RaisePropertyChanged("UpdateStatusText");
        }

        private enum UpdateStatusKind
        {
            None,
            Checking,
            Available,
            Forced,
            Downloading,
            Ready,
            NoUpdate,
            Failed,
            ApplyFailed,
        }
    }
}
