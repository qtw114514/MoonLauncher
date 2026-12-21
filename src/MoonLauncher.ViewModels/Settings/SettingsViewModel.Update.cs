using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Updates;
using MoonLauncher.ViewModels.Ui.More;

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
        private CancellationTokenSource _updateCheckCts;

        public Action OpenTaskDrawerRequested { get; set; }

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
                RaisePropertyChanged("HasAvailableUpdate");
                if (ApplyUpdateCommand != null)
                {
                    ApplyUpdateCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public bool HasAvailableUpdate
        {
            get { return _updateResult != null && _updateResult.HasUpdate; }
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
                    case UpdateStatusKind.Cancelled:
                        return L.Tasks.StatusCancelled;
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

        public RelayCommand CancelUpdateCheckCommand { get; private set; }

        public bool IsCheckingUpdate { get { return _updateCheckCts != null; } }

        public string AutoCheckUpdatesLabel { get { return L.SettingsUi.AutoCheckUpdates; } }
        public string CheckUpdateText { get { return L.SettingsUi.CheckUpdate; } }
        public string ApplyUpdateText { get { return L.SettingsUi.ApplyUpdate; } }
        public string CancelUpdateCheckText { get { return L.Ui.CommonCancel; } }

        public async Task CheckUpdateAsync()
        {
            if (_updates == null || _updateCheckCts != null)
            {
                return;
            }

            _updateCheckCts = new CancellationTokenSource();
            CancellationTokenSource current = _updateCheckCts;
            RaiseUpdateCheckState();
            SetUpdateStatus(UpdateStatusKind.Checking, null);
            try
            {
                UpdateCheckResult result = await _updates.CheckForUpdateAsync(current.Token).ConfigureAwait(false);
                if (result == null)
                {
                    SetUpdateStatus(UpdateStatusKind.Failed, null);
                    return;
                }

                SyncUpdateResult(result);
            }
            catch (OperationCanceledException) when (current.IsCancellationRequested)
            {
                SetUpdateStatus(UpdateStatusKind.Cancelled, null);
            }
            catch (Exception ex)
            {
                SetUpdateStatus(UpdateStatusKind.Failed, UpdateErrorMessage.Describe(ex));
            }
            finally
            {
                await RunOnUiAsync(() =>
                {
                    if (ReferenceEquals(_updateCheckCts, current))
                    {
                        _updateCheckCts = null;
                    }

                    current.Dispose();
                    RaiseUpdateCheckState();
                }).ConfigureAwait(false);
            }
        }

        private void CancelUpdateCheck()
        {
            if (_updateCheckCts != null)
            {
                _updateCheckCts.Cancel();
            }
        }

        private void RaiseUpdateCheckState()
        {
            RaisePropertyChanged("IsCheckingUpdate");
            CheckUpdateCommand.RaiseCanExecuteChanged();
            CancelUpdateCheckCommand.RaiseCanExecuteChanged();
        }

        public async Task ApplyUpdateAsync()
        {
            UpdateCheckResult result = UpdateResult;
            if (_updates == null || result == null || !result.HasUpdate || _isApplyingUpdate)
            {
                return;
            }

            if (_dialogs != null)
            {
                bool confirmed = await _dialogs.ShowConfirmAsync(
                    UpdateDialogPrompt.BuildTitle(result),
                    UpdateDialogPrompt.BuildMessage(result)).ConfigureAwait(false);
                if (!confirmed)
                {
                    return;
                }
            }

            await ApplyUpdateConfirmedAsync(result).ConfigureAwait(false);
        }

        public async Task ApplyUpdateConfirmedAsync(UpdateCheckResult result)
        {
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
                Action openDrawer = OpenTaskDrawerRequested;
                if (openDrawer != null)
                {
                    openDrawer();
                }
            });
            SetUpdateStatus(UpdateStatusKind.Downloading, null);
            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            MoonLauncher.Core.Ui.Tasks.TaskWorkContext taskContext = null;
            IProgress<double> progress = new InlineProgress<double>(ratio =>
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
                    RunOnUi(() =>
                    {
                        _isApplyingUpdate = true;
                        ApplyUpdateCommand.RaiseCanExecuteChanged();
                    });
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
                        RunOnUi(() =>
                        {
                            _isApplyingUpdate = false;
                            ApplyUpdateCommand.RaiseCanExecuteChanged();
                        });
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

                    if (snapshot == null || !snapshot.IsActive)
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

        private void OnUpdateCheckCompleted(UpdateCheckResult result)
        {
            if (result != null)
            {
                SyncUpdateResult(result);
            }
        }

        private void SyncUpdateResult(UpdateCheckResult result)
        {
            RunOnUi(() => UpdateResult = result);
            if (result.HasUpdate && result.Artifact != null)
            {
                SetUpdateStatus(result.IsForced ? UpdateStatusKind.Forced : UpdateStatusKind.Available, null, result.Artifact.Version);
            }
            else
            {
                SetUpdateStatus(UpdateStatusKind.NoUpdate, null);
            }
        }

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
            CheckUpdateCommand = new AsyncRelayCommand(CheckUpdateAsync, () => _updates != null && _updateCheckCts == null);
            CancelUpdateCheckCommand = new RelayCommand(CancelUpdateCheck, () => _updateCheckCts != null);
            ApplyUpdateCommand = new AsyncRelayCommand(ApplyUpdateAsync, () => !_isApplyingUpdate && _updates != null && UpdateResult != null && UpdateResult.HasUpdate);
            if (_updates != null)
            {
                _updates.CheckCompleted += OnUpdateCheckCompleted;
                if (_updates.LatestResult != null)
                {
                    SyncUpdateResult(_updates.LatestResult);
                }
            }
        }

        private void RefreshUpdateLabels()
        {
            RaisePropertyChanged("AutoCheckUpdatesLabel");
            RaisePropertyChanged("CheckUpdateText");
            RaisePropertyChanged("ApplyUpdateText");
            RaisePropertyChanged("CancelUpdateCheckText");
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
            Cancelled,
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
