using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Maintenance;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.ViewModels.Ui.More
{
    public sealed partial class MoreViewModel : LocalizedViewModelBase, ISectionAwareViewModel
    {
        public const string ProjectUrl = "https://github.com/qtw114514/MoonLauncher";

        private readonly IMaintenanceService _maintenance;
        private readonly IUpdateFacade _updates;
        private readonly IFilePickerService _filePicker;
        private readonly IDialogService _dialogs;
        private readonly INotificationService _notifications;
        private readonly IShellService _shell;
        private readonly IClipboardService _clipboard;
        private readonly INavigationService _navigation;
        private readonly ITaskService _tasks;

        private string _selectedSection = "maintenance";
        private string _launcherLogText = string.Empty;
        private IList<SourceConnectivityResult> _sourceResults = new List<SourceConnectivityResult>();
        private CacheCleanupResult _cleanupResult;
        private UpdateCheckResult _updateResult;
        private StatusKind _statusKind;
        private object _statusArgument;
        private object _secondStatusArgument;
        private bool _isLogDialogOpen;
        private bool _viewingGameLog;
        private bool _isCrashDialogOpen;
        private IList<CrashReportOption> _crashReports = new List<CrashReportOption>();
        private CrashReportOption _selectedCrashReport;
        private bool _isSourcesDialogOpen;
        private bool _isApplyingUpdate;
        private System.Threading.CancellationTokenSource _updateCheckCts;

        public Action OpenTaskDrawerRequested { get; set; }

        public MoreViewModel(
            IUiDispatcher dispatcher,
            IMaintenanceService maintenance,
            IUpdateFacade updates,
            IFilePickerService filePicker,
            IDialogService dialogs,
            INotificationService notifications,
            IShellService shell,
            IClipboardService clipboard = null,
            INavigationService navigation = null,
            ITaskService tasks = null)
            : base(dispatcher)
        {
            if (maintenance == null)
            {
                throw new ArgumentNullException("maintenance");
            }

            if (updates == null)
            {
                throw new ArgumentNullException("updates");
            }

            if (filePicker == null)
            {
                throw new ArgumentNullException("filePicker");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            if (notifications == null)
            {
                throw new ArgumentNullException("notifications");
            }

            if (shell == null)
            {
                throw new ArgumentNullException("shell");
            }

            _maintenance = maintenance;
            _updates = updates;
            _filePicker = filePicker;
            _dialogs = dialogs;
            _notifications = notifications;
            _shell = shell;
            _clipboard = clipboard;
            _navigation = navigation;
            _tasks = tasks;

            AnalyzeCrashCommand = new AsyncRelayCommand(AnalyzeCrashAsync, null);
            CloseCrashDialogCommand = new RelayCommand(CloseCrashDialog, null);
            ConfirmCrashAnalysisCommand = new AsyncRelayCommand(ConfirmCrashAnalysisAsync, null);
            PickCrashFileCommand = new AsyncRelayCommand(PickCrashFileAsync, null);
            ViewLauncherLogCommand = new AsyncRelayCommand(ViewLauncherLogAsync, null);
            ViewGameLogCommand = new AsyncRelayCommand(ViewGameLogAsync, null);
            CleanCacheCommand = new AsyncRelayCommand(CleanCacheAsync, null);
            TestSourcesCommand = new AsyncRelayCommand(TestSourcesAsync, null);
            OpenProjectCommand = new RelayCommand(() => _shell.OpenUrl(ProjectUrl), null);
            CheckUpdateCommand = new AsyncRelayCommand(CheckUpdateAsync, () => _updateCheckCts == null);
            CancelUpdateCheckCommand = new RelayCommand(CancelUpdateCheck, () => _updateCheckCts != null);
            ApplyUpdateCommand = new AsyncRelayCommand(ApplyUpdateAsync, () => !_isApplyingUpdate && UpdateResult != null && UpdateResult.HasUpdate);
            OpenDataDirectoryCommand = new RelayCommand(() => _shell.OpenFolder(_maintenance.DataDirectory), null);
            CloseLogDialogCommand = new RelayCommand(CloseLogDialog, null);
            CopyLogCommand = new RelayCommand(CopyLog, null);
            CloseSourcesDialogCommand = new RelayCommand(CloseSourcesDialog, null);
            ShowTasksCommand = new RelayCommand(() => SelectSection("tasks"), null);
            BackToMoreCommand = new RelayCommand(() => SelectSection("maintenance"), null);
            OpenWidgetsCommand = new RelayCommand(OpenWidgets, () => _navigation != null);
            InitializeDesign();
            _updates.CheckCompleted += OnUpdateCheckCompleted;
            if (_updates.LatestResult != null)
            {
                SyncUpdateResult(_updates.LatestResult);
            }
        }

        public AsyncRelayCommand AnalyzeCrashCommand { get; private set; }
        public RelayCommand CloseCrashDialogCommand { get; private set; }
        public AsyncRelayCommand ConfirmCrashAnalysisCommand { get; private set; }
        public AsyncRelayCommand PickCrashFileCommand { get; private set; }
        public RelayCommand OpenWidgetsCommand { get; private set; }

        private void OpenWidgets()
        {
            if (_navigation != null)
            {
                _navigation.NavigateTo(PageKeys.Widgets);
            }
        }

        public bool IsCrashDialogOpen
        {
            get { return _isCrashDialogOpen; }
            private set
            {
                if (_isCrashDialogOpen == value)
                {
                    return;
                }

                _isCrashDialogOpen = value;
                RaisePropertyChanged("IsCrashDialogOpen");
            }
        }

        public IList<CrashReportOption> CrashReports
        {
            get { return _crashReports; }
            private set
            {
                _crashReports = value ?? new List<CrashReportOption>();
                RaisePropertyChanged("CrashReports");
                RaisePropertyChanged("HasCrashReports");
                RaisePropertyChanged("CrashNoteText");
            }
        }

        public bool HasCrashReports
        {
            get { return _crashReports.Count > 0; }
        }

        public CrashReportOption SelectedCrashReport
        {
            get { return _selectedCrashReport; }
            set
            {
                if (ReferenceEquals(_selectedCrashReport, value))
                {
                    return;
                }

                _selectedCrashReport = value;
                RaisePropertyChanged("SelectedCrashReport");
            }
        }

        public string CrashDialogTitle { get { return L.More.CrashDialogTitle; } }
        public string CrashSelectLabel { get { return L.More.CrashSelectLabel; } }
        public string CrashNoteText { get { return HasCrashReports ? L.More.CrashNote : L.More.CrashNoReports; } }
        public string CrashAdviceTitle { get { return L.More.CrashAdviceTitle; } }
        public string CrashAdviceTag { get { return L.More.CrashAdviceTag; } }
        public string CrashAdviceText { get { return L.More.CrashAdviceText; } }
        public string CrashPickLabel { get { return L.More.CrashPick; } }
        public string CrashDoneLabel { get { return L.Ui.CommonDone; } }

        public AsyncRelayCommand ViewLauncherLogCommand { get; private set; }

        public AsyncRelayCommand ViewGameLogCommand { get; private set; }

        public AsyncRelayCommand CleanCacheCommand { get; private set; }

        public AsyncRelayCommand TestSourcesCommand { get; private set; }

        public RelayCommand OpenProjectCommand { get; private set; }

        public AsyncRelayCommand CheckUpdateCommand { get; private set; }

        public RelayCommand CancelUpdateCheckCommand { get; private set; }

        public bool IsCheckingUpdate { get { return _updateCheckCts != null; } }

        public AsyncRelayCommand ApplyUpdateCommand { get; private set; }

        public RelayCommand OpenDataDirectoryCommand { get; private set; }

        public RelayCommand CloseLogDialogCommand { get; private set; }

        public RelayCommand CloseSourcesDialogCommand { get; private set; }
        public RelayCommand CopyLogCommand { get; private set; }

        public RelayCommand ShowTasksCommand { get; private set; }

        public bool IsLogDialogOpen
        {
            get { return _isLogDialogOpen; }
            private set
            {
                if (_isLogDialogOpen == value)
                {
                    return;
                }

                _isLogDialogOpen = value;
                RaisePropertyChanged("IsLogDialogOpen");
            }
        }

        public bool IsSourcesDialogOpen
        {
            get { return _isSourcesDialogOpen; }
            private set
            {
                if (_isSourcesDialogOpen == value)
                {
                    return;
                }

                _isSourcesDialogOpen = value;
                RaisePropertyChanged("IsSourcesDialogOpen");
            }
        }

        public string LogDialogTitle { get { return _viewingGameLog ? L.More.GameLogTitle : L.More.LauncherLogTitle; } }

        public string SourcesDialogTitle { get { return L.More.SourcesTitle; } }

        public string DialogCloseLabel { get { return L.Ui.CommonDone; } }

        public string CopyDiagnosticsLabel { get { return L.More.CopyDiagnostics; } }

        public RelayCommand BackToMoreCommand { get; private set; }

        public sealed class CrashReportOption
        {
            internal CrashReportOption(string path)
            {
                Path = path;
            }

            public string Path { get; private set; }

            public string FileName
            {
                get { return System.IO.Path.GetFileName(Path); }
            }
        }

        public string MaintenanceTitle { get { return L.More.MaintenanceTitle; } }
        public string MaintenanceDescription { get { return L.More.MaintenanceDescription; } }
        public string AnalyzeCrashTitle { get { return L.More.AnalyzeCrashTitle; } }
        public string AnalyzeCrashDescription { get { return L.More.AnalyzeCrashDescription; } }
        public string AnalyzeCrashButtonText { get { return L.More.AnalyzeCrashButton; } }
        public string LauncherLogTitle { get { return L.More.LauncherLogTitle; } }
        public string LauncherLogDescription { get { return L.More.LauncherLogDescription; } }
        public string ViewLogButtonText { get { return L.More.ViewLogButton; } }
        public string ViewGameLogButtonText { get { return L.More.ViewGameLogButton; } }
        public string GameLogTitleText { get { return L.More.GameLogTitle; } }
        public string GameLogDescriptionText { get { return L.More.GameLogDescription; } }
        public string CacheTitle { get { return L.More.CacheTitle; } }
        public string CacheDescription { get { return L.More.CacheDescription; } }
        public string CleanCacheButtonText { get { return L.More.CleanCacheButton; } }
        public string SourcesTitle { get { return L.More.SourcesTitle; } }
        public string SourcesDescription { get { return L.More.SourcesDescription; } }
        public string TestSourcesButtonText { get { return L.More.TestSourcesButton; } }
        public string AboutTitle { get { return L.More.AboutTitle; } }
        public string AboutTagline { get { return L.More.AboutTagline; } }
        public string AboutDescription { get { return L.More.AboutDescription; } }
        public string ProjectHomeButtonText { get { return L.More.ProjectHomeButton; } }
        public string CheckUpdateButtonText { get { return L.More.CheckUpdateButton; } }
        public string CancelUpdateCheckText { get { return L.Ui.CommonCancel; } }
        public string ApplyUpdateButtonText { get { return L.SettingsUi.ApplyUpdate; } }
        public string OpenDataDirectoryButtonText { get { return L.More.OpenDataDirectoryButton; } }
        public string FaqTitle { get { return L.More.FaqTitle; } }
        public string FaqContent { get { return L.More.FaqContent; } }
        public string AcknowledgementsTitle { get { return L.More.AcknowledgementsTitle; } }
        public string AcknowledgementsContent { get { return L.More.AcknowledgementsContent; } }
        public string TasksTitle { get { return L.Ui.TasksTitle; } }
        public string TasksDescription { get { return L.More.TasksDescription; } }
        public string BackToMoreButtonText { get { return L.More.BackToMore; } }
        public string WidgetsEntryTitle { get { return L.Widgets.EntryTitle; } }
        public string WidgetsEntryDescription { get { return L.Widgets.EntryDescription; } }
        public string WidgetsEntryButtonText { get { return L.Widgets.EntryButton; } }

        public string VersionText
        {
            get
            {
                Version version = typeof(MoreViewModel).GetTypeInfo().Assembly.GetName().Version;
                return string.Format("{0}.{1}.{2}", version.Major, version.Minor, version.Build);
            }
        }

        public string VersionDescription
        {
            get { return string.Format(L.More.VersionFormat, VersionText); }
        }

        public string SelectedSection
        {
            get { return _selectedSection; }
            private set
            {
                if (_selectedSection == value)
                {
                    return;
                }

                _selectedSection = value;
                RaisePropertyChanged("SelectedSection");
                RaisePropertyChanged("IsTasksVisible");
                RaisePropertyChanged("IsMoreHomeVisible");
            }
        }

        public bool IsTasksVisible
        {
            get { return SelectedSection == "tasks"; }
        }

        public bool IsMoreHomeVisible
        {
            get { return !IsTasksVisible; }
        }

        public string LauncherLogText
        {
            get { return _launcherLogText; }
            private set
            {
                _launcherLogText = value ?? string.Empty;
                RaisePropertyChanged("LauncherLogText");
            }
        }

        public IList<SourceConnectivityResult> SourceResults
        {
            get { return _sourceResults; }
            private set
            {
                _sourceResults = value ?? new List<SourceConnectivityResult>();
                RaisePropertyChanged("SourceResults");
                RaisePropertyChanged("HasSourceResults");
            }
        }

        public bool HasSourceResults
        {
            get { return SourceResults.Count > 0; }
        }

        public CacheCleanupResult CleanupResult
        {
            get { return _cleanupResult; }
            private set
            {
                _cleanupResult = value;
                RaisePropertyChanged("CleanupResult");
            }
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

        public string StatusText
        {
            get
            {
                switch (_statusKind)
                {
                    case StatusKind.CacheCleaned:
                        return string.Format(L.More.CacheCleaned, _statusArgument);
                    case StatusKind.SourcesTested:
                        return string.Format(L.More.SourcesTested, _statusArgument, _secondStatusArgument);
                    case StatusKind.UpdateChecking:
                        return L.SettingsUi.CheckingUpdates;
                    case StatusKind.UpdateCancelled:
                        return L.Tasks.StatusCancelled;
                    case StatusKind.UpdateAvailable:
                        return string.Format(L.More.UpdateAvailable, _statusArgument);
                    case StatusKind.UpdateDownloading:
                        return L.SettingsUi.UpdateDownloading;
                    case StatusKind.UpdateReady:
                        return L.SettingsUi.UpdateReady;
                    case StatusKind.UpdateApplyFailed:
                        return _statusArgument as string ?? L.Updates.DownloadValidationFailed;
                    case StatusKind.NoUpdate:
                        return L.More.NoUpdate;
                    case StatusKind.OperationFailed:
                        return L.More.OperationFailed;
                    default:
                        return string.Empty;
                }
            }
        }

        public string UpdateStatusText
        {
            get
            {
                switch (_statusKind)
                {
                    case StatusKind.UpdateChecking:
                        return L.SettingsUi.CheckingUpdates;
                    case StatusKind.UpdateCancelled:
                        return L.Tasks.StatusCancelled;
                    case StatusKind.UpdateAvailable:
                        return string.Format(L.More.UpdateAvailable, _statusArgument);
                    case StatusKind.UpdateDownloading:
                        return L.SettingsUi.UpdateDownloading;
                    case StatusKind.UpdateReady:
                        return L.SettingsUi.UpdateReady;
                    case StatusKind.UpdateApplyFailed:
                        return _statusArgument as string ?? L.Updates.DownloadValidationFailed;
                    case StatusKind.NoUpdate:
                        return L.More.NoUpdate;
                    default:
                        return string.Empty;
                }
            }
        }

        public void SelectSection(string section)
        {
            SelectedSection = string.Equals(section, "tasks", StringComparison.Ordinal) ? "tasks" : "maintenance";
        }

        public Task AnalyzeCrashAsync()
        {
            var options = new List<CrashReportOption>();
            IList<string> paths = _maintenance.ListCrashReports();
            for (int i = 0; i < paths.Count; i++)
            {
                options.Add(new CrashReportOption(paths[i]));
            }

            CrashReports = options;
            SelectedCrashReport = options.Count > 0 ? options[0] : null;
            IsCrashDialogOpen = true;
            return Task.CompletedTask;
        }

        public void CloseCrashDialog()
        {
            IsCrashDialogOpen = false;
        }

        public async Task ConfirmCrashAnalysisAsync()
        {
            CrashReportOption option = SelectedCrashReport;
            if (option == null)
            {
                await PickCrashFileAsync().ConfigureAwait(false);
                return;
            }

            IsCrashDialogOpen = false;
            await AnalyzeCrashFileAsync(option.Path).ConfigureAwait(false);
        }

        public async Task PickCrashFileAsync()
        {
            string path = await _filePicker.PickFileAsync(L.More.LogFileFilter).ConfigureAwait(false);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            RunOnUi(() => IsCrashDialogOpen = false);
            await AnalyzeCrashFileAsync(path).ConfigureAwait(false);
        }

        private async Task AnalyzeCrashFileAsync(string path)
        {
            try
            {
                var report = await _maintenance.AnalyzeCrashAsync(path).ConfigureAwait(false);
                await _dialogs.ShowCrashAsync(report).ConfigureAwait(false);
            }
            catch (Exception)
            {
                await ShowOperationFailed().ConfigureAwait(false);
            }
        }

        public void CopyLog()
        {
            if (_clipboard == null || string.IsNullOrEmpty(LauncherLogText))
            {
                return;
            }

            _clipboard.SetText(LauncherLogText);
            _notifications.Show(L.More.LauncherLogTitle, L.More.LogCopied);
        }

        public void CloseLogDialog()
        {
            IsLogDialogOpen = false;
        }

        public void CloseSourcesDialog()
        {
            IsSourcesDialogOpen = false;
        }

        // Core 层 ConfigureAwait(false)，await 之后已不在 UI 线程；状态变更统一经 RunOnUi 回 UI，
        // 否则 PropertyChanged 在非 UI 线程触发会让 Avalonia 直接抛未处理异常（进程闪退）
        public async Task ViewLauncherLogAsync()
        {
            try
            {
                string text = await _maintenance.ReadLauncherLogAsync().ConfigureAwait(false);
                RunOnUi(() =>
                {
                    _viewingGameLog = false;
                    RaisePropertyChanged("LogDialogTitle");
                    LauncherLogText = text.Length == 0 ? L.More.LogEmpty : text;
                    IsLogDialogOpen = true;
                });
            }
            catch (Exception)
            {
                await ShowOperationFailed().ConfigureAwait(false);
            }
        }

        private async Task ViewGameLogAsync()
        {
            try
            {
                string text = await _maintenance.ReadLatestGameLogAsync().ConfigureAwait(false);
                RunOnUi(() =>
                {
                    _viewingGameLog = true;
                    LauncherLogText = text.Length == 0 ? L.More.LogEmpty : text;
                    RaisePropertyChanged("LogDialogTitle");
                    IsLogDialogOpen = true;
                });
            }
            catch (Exception)
            {
                await ShowOperationFailed().ConfigureAwait(false);
            }
        }

        public async Task CleanCacheAsync()
        {
            try
            {
                CacheCleanupResult result = await _maintenance.CleanCacheAsync().ConfigureAwait(false);
                RunOnUi(() =>
                {
                    CleanupResult = result;
                    SetStatus(StatusKind.CacheCleaned, result.DeletedFileCount);
                    _notifications.Show(L.More.MaintenanceTitle, StatusText);
                });
            }
            catch (Exception)
            {
                await ShowOperationFailed().ConfigureAwait(false);
            }
        }

        public async Task TestSourcesAsync()
        {
            try
            {
                IList<SourceConnectivityResult> results = await _maintenance.TestSourcesAsync().ConfigureAwait(false);
                RunOnUi(() =>
                {
                    SourceResults = results;
                    int reachable = 0;
                    foreach (SourceConnectivityResult result in SourceResults)
                    {
                        if (result.IsReachable)
                        {
                            reachable++;
                        }
                    }

                    SetStatus(StatusKind.SourcesTested, reachable, SourceResults.Count);
                    IsSourcesDialogOpen = true;
                });
            }
            catch (Exception)
            {
                await ShowOperationFailed().ConfigureAwait(false);
            }
        }

        public async Task CheckUpdateAsync()
        {
            if (_updateCheckCts != null)
            {
                return;
            }

            _updateCheckCts = new System.Threading.CancellationTokenSource();
            System.Threading.CancellationTokenSource current = _updateCheckCts;
            RaiseUpdateCheckState();
            RunOnUi(() => SetStatus(StatusKind.UpdateChecking));
            try
            {
                UpdateCheckResult result = await _updates.CheckForUpdateAsync(current.Token).ConfigureAwait(false);
                if (result == null)
                {
                    await ShowOperationFailed().ConfigureAwait(false);
                    return;
                }

                RunOnUi(() =>
                {
                    UpdateResult = result;
                    if (result.HasUpdate)
                    {
                        SetStatus(StatusKind.UpdateAvailable, result.Artifact.Version);
                    }
                    else
                    {
                        SetStatus(StatusKind.NoUpdate);
                    }

                    _notifications.Show(L.More.CheckUpdateButton, StatusText);
                });
            }
            catch (OperationCanceledException) when (current.IsCancellationRequested)
            {
                RunOnUi(() => SetStatus(StatusKind.UpdateCancelled));
            }
            catch (Exception ex)
            {
                await ShowOperationFailed(UpdateErrorMessage.Describe(ex)).ConfigureAwait(false);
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
            if (result == null || !result.HasUpdate || _isApplyingUpdate)
            {
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(
                UpdateDialogPrompt.BuildTitle(result),
                UpdateDialogPrompt.BuildMessage(result)).ConfigureAwait(false);
            if (!confirmed)
            {
                return;
            }

            if (_tasks != null)
            {
                await ApplyUpdateTaskAsync(result).ConfigureAwait(false);
                return;
            }

            RunOnUi(() =>
            {
                _isApplyingUpdate = true;
                ApplyUpdateCommand.RaiseCanExecuteChanged();
                SetStatus(StatusKind.UpdateDownloading);
            });
            try
            {
                bool applying = await _updates.DownloadAndApplyAsync(result, null, System.Threading.CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() => SetStatus(applying ? StatusKind.UpdateReady : StatusKind.UpdateApplyFailed));
            }
            catch (Exception ex)
            {
                string detail = UpdateErrorMessage.Describe(ex);
                RunOnUi(() => SetStatus(StatusKind.UpdateApplyFailed, detail));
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

        private async Task ApplyUpdateTaskAsync(UpdateCheckResult result)
        {
            RunOnUi(() =>
            {
                _isApplyingUpdate = true;
                ApplyUpdateCommand.RaiseCanExecuteChanged();
                SetStatus(StatusKind.UpdateDownloading);
                Action openDrawer = OpenTaskDrawerRequested;
                if (openDrawer != null)
                {
                    openDrawer();
                }
            });

            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskWorkContext taskContext = null;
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
                        RunOnUi(() => SetStatus(applying ? StatusKind.UpdateReady : StatusKind.UpdateApplyFailed));
                    }
                    catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                    {
                        RunOnUi(() => SetStatus(StatusKind.UpdateAvailable, version));
                        throw;
                    }
                    catch (Exception ex)
                    {
                        string detail = UpdateErrorMessage.Describe(ex);
                        RunOnUi(() => SetStatus(StatusKind.UpdateApplyFailed, detail));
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
                    TaskSnapshot snapshot = null;
                    foreach (TaskSnapshot item in _tasks.GetTasks())
                    {
                        if (item.Id == taskId)
                        {
                            snapshot = item;
                            break;
                        }
                    }

                    if (snapshot != null && snapshot.IsActive)
                    {
                        return;
                    }

                    if (snapshot != null && snapshot.State == TaskState.Cancelled)
                    {
                        RunOnUi(() => SetStatus(StatusKind.UpdateAvailable, version));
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
            RunOnUi(() =>
            {
                UpdateResult = result;
                if (result.HasUpdate && result.Artifact != null)
                {
                    SetStatus(StatusKind.UpdateAvailable, result.Artifact.Version);
                }
                else
                {
                    SetStatus(StatusKind.NoUpdate);
                }
            });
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

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("MaintenanceTitle");
            RaisePropertyChanged("MaintenanceDescription");
            RaisePropertyChanged("AnalyzeCrashTitle");
            RaisePropertyChanged("AnalyzeCrashDescription");
            RaisePropertyChanged("AnalyzeCrashButtonText");
            RaisePropertyChanged("LauncherLogTitle");
            RaisePropertyChanged("LauncherLogDescription");
            RaisePropertyChanged("ViewLogButtonText");
            RaisePropertyChanged("GameLogTitleText");
                RaisePropertyChanged("ViewGameLogButtonText");
            RaisePropertyChanged("GameLogDescriptionText");
            RaisePropertyChanged("LogDialogTitle");
            RaisePropertyChanged("CacheTitle");
            RaisePropertyChanged("CacheDescription");
            RaisePropertyChanged("CleanCacheButtonText");
            RaisePropertyChanged("SourcesTitle");
            RaisePropertyChanged("SourcesDescription");
            RaisePropertyChanged("TestSourcesButtonText");
            RaisePropertyChanged("AboutTitle");
            RaisePropertyChanged("AboutTagline");
            RaisePropertyChanged("AboutDescription");
            RaisePropertyChanged("VersionDescription");
            RaisePropertyChanged("ProjectHomeButtonText");
            RaisePropertyChanged("CheckUpdateButtonText");
            RaisePropertyChanged("CancelUpdateCheckText");
            RaisePropertyChanged("ApplyUpdateButtonText");
            RaisePropertyChanged("OpenDataDirectoryButtonText");
            RaisePropertyChanged("FaqTitle");
            RaisePropertyChanged("FaqContent");
            RaisePropertyChanged("AcknowledgementsTitle");
            RaisePropertyChanged("AcknowledgementsContent");
            RaisePropertyChanged("TasksTitle");
            RaisePropertyChanged("TasksDescription");
            RaisePropertyChanged("BackToMoreButtonText");
            RaisePropertyChanged("WidgetsEntryTitle");
            RaisePropertyChanged("WidgetsEntryDescription");
            RaisePropertyChanged("WidgetsEntryButtonText");
            RefreshDesignLabels();
            RaisePropertyChanged("StatusText");
        }

        private void SetStatus(StatusKind kind, object argument = null, object secondArgument = null)
        {
            _statusKind = kind;
            _statusArgument = argument;
            _secondStatusArgument = secondArgument;
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("UpdateStatusText");
        }

        private Task ShowOperationFailed(string message = null)
        {
            RunOnUi(() => SetStatus(StatusKind.OperationFailed));
            return _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, message ?? L.More.OperationFailed);
        }

        private enum StatusKind
        {
            None,
            CacheCleaned,
            SourcesTested,
            UpdateChecking,
            UpdateCancelled,
            UpdateAvailable,
            UpdateDownloading,
            UpdateReady,
            UpdateApplyFailed,
            NoUpdate,
            OperationFailed,
        }
    }
}
