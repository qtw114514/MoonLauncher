using System;
using System.Globalization;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;

namespace MoonLauncher.ViewModels.Ui.Tasks
{
    public sealed class TaskRowViewModel : ViewModelBase
    {
        private const int ZeroSpeedHoldTicks = 3;

        private readonly ITaskService _service;
        private readonly MoonLauncher.Abstractions.Ui.IDialogService _dialogs;
        private TaskSnapshot _snapshot;
        private double _displaySpeed;
        private int _zeroSpeedTicks;

        internal TaskRowViewModel(ITaskService service, TaskSnapshot snapshot, MoonLauncher.Abstractions.Ui.IDialogService dialogs = null)
        {
            _service = service;
            _snapshot = snapshot;
            _dialogs = dialogs;
            _displaySpeed = snapshot.IsActive && snapshot.State == TaskState.Running
                ? Math.Max(0, snapshot.SpeedBytesPerSecond)
                : 0;
            PauseCommand = new RelayCommand(() => _service.Pause(Id), () => CanPause);
            ResumeCommand = new RelayCommand(() => _service.Resume(Id), () => CanResume);
            CancelCommand = new RelayCommand(() => _service.Cancel(Id), () => CanCancel);
            RetryCommand = new RelayCommand(() => _service.Retry(Id), () => CanRetry);
            ViewErrorCommand = new RelayCommand(() =>
            {
                if (_dialogs != null)
                {
                    var ignored = _dialogs.ShowMessageAsync(Title, Error);
                }
            }, () => CanViewError);
        }

        public string Id
        {
            get { return _snapshot.Id; }
        }

        public string Title
        {
            get { return _snapshot.Title; }
        }

        public string Detail
        {
            get { return _snapshot.Detail; }
        }

        public string Error
        {
            get { return _snapshot.Error; }
        }

        public bool HasError
        {
            get { return !string.IsNullOrEmpty(Error); }
        }

        public TaskState State
        {
            get { return _snapshot.State; }
        }

        public double Progress
        {
            get { return _snapshot.Progress; }
        }

        public string ProgressText
        {
            get { return string.Format(CultureInfo.CurrentCulture, L.Tasks.ProgressFormat, Progress); }
        }

        public double SpeedBytesPerSecond
        {
            get { return _displaySpeed; }
        }

        public bool HasSpeed
        {
            get { return SpeedBytesPerSecond > 0; }
        }

        public string SpeedText
        {
            get { return FormatSpeed(SpeedBytesPerSecond); }
        }

        public bool HasBytes
        {
            get { return _snapshot.ReceivedBytes >= 0 && _snapshot.TotalBytes > 0; }
        }

        public string BytesText
        {
            get
            {
                return string.Format(
                    CultureInfo.CurrentCulture,
                    L.Tasks.ByteTransferFormat,
                    FormatBytes(_snapshot.ReceivedBytes),
                    FormatBytes(_snapshot.TotalBytes));
            }
        }

        public bool HasSource
        {
            get { return !string.IsNullOrEmpty(_snapshot.Source); }
        }

        public string SourceText
        {
            get { return string.Format(CultureInfo.CurrentCulture, L.Tasks.SourceFormat, _snapshot.Source); }
        }

        public bool ShowProgress
        {
            get { return _snapshot.IsActive; }
        }

        public int Attempt
        {
            get { return _snapshot.Attempt; }
        }

        public DateTime CreatedAt
        {
            get { return _snapshot.CreatedAt; }
        }

        public DateTime StartedAt
        {
            get { return _snapshot.StartedAt; }
        }

        public DateTime? FinishedAt
        {
            get { return _snapshot.FinishedAt; }
        }

        public string StatusText
        {
            get
            {
                switch (State)
                {
                    case TaskState.Running:
                        return L.Tasks.StatusRunning;
                    case TaskState.Queued:
                        return L.Tasks.StatusQueued;
                    case TaskState.Paused:
                        return L.Tasks.StatusPaused;
                    case TaskState.Completed:
                        return L.Tasks.StatusCompleted;
                    case TaskState.Failed:
                        return L.Tasks.StatusFailed;
                    case TaskState.Cancelled:
                        return L.Tasks.StatusCancelled;
                    default:
                        return string.Empty;
                }
            }
        }

        public bool CanPause
        {
            get { return _snapshot.CanPause && (State == TaskState.Running || State == TaskState.Queued) && !_snapshot.IsCancellationRequested; }
        }

        public bool CanResume
        {
            get { return State == TaskState.Paused && !_snapshot.IsCancellationRequested; }
        }

        public bool CanCancel
        {
            get { return _snapshot.IsActive && !_snapshot.IsCancellationRequested; }
        }

        public bool CanRetry
        {
            get { return State == TaskState.Failed || State == TaskState.Cancelled; }
        }

        public bool CanViewError
        {
            get { return HasError && _dialogs != null; }
        }

        public string ViewErrorText
        {
            get { return L.Tasks.ViewError; }
        }

        public string PauseText
        {
            get { return L.Tasks.Pause; }
        }

        public string ResumeText
        {
            get { return L.Tasks.Resume; }
        }

        public string CancelText
        {
            get { return L.Tasks.Cancel; }
        }

        public string RetryText
        {
            get { return L.Tasks.Retry; }
        }

        public RelayCommand PauseCommand { get; private set; }

        public RelayCommand ResumeCommand { get; private set; }

        public RelayCommand CancelCommand { get; private set; }

        public RelayCommand RetryCommand { get; private set; }

        public RelayCommand ViewErrorCommand { get; private set; }

        internal void Update(TaskSnapshot snapshot)
        {
            _snapshot = snapshot;
            double rawSpeed = Math.Max(0, snapshot.SpeedBytesPerSecond);
            if (!snapshot.IsActive || snapshot.State != TaskState.Running)
            {
                _displaySpeed = 0;
                _zeroSpeedTicks = 0;
            }
            else if (rawSpeed > 0)
            {
                _displaySpeed = _displaySpeed <= 0 ? rawSpeed : (_displaySpeed * 0.5 + rawSpeed * 0.5);
                _zeroSpeedTicks = 0;
            }
            else if (_displaySpeed > 0 && ++_zeroSpeedTicks >= ZeroSpeedHoldTicks)
            {
                _displaySpeed = 0;
            }

            RaisePropertyChanged(string.Empty);
            RefreshCommands();
        }

        internal void RefreshLocalized()
        {
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("ProgressText");
            RaisePropertyChanged("SpeedText");
            RaisePropertyChanged("BytesText");
            RaisePropertyChanged("SourceText");
            RaisePropertyChanged("ViewErrorText");
        }

        private void RefreshCommands()
        {
            PauseCommand.RaiseCanExecuteChanged();
            ResumeCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
            RetryCommand.RaiseCanExecuteChanged();
            ViewErrorCommand.RaiseCanExecuteChanged();
        }

        private static string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond >= 1024 * 1024 * 1024)
            {
                return string.Format(CultureInfo.CurrentCulture, L.Tasks.GigabytesPerSecond, bytesPerSecond / (1024 * 1024 * 1024));
            }

            if (bytesPerSecond >= 1024 * 1024)
            {
                return string.Format(CultureInfo.CurrentCulture, L.Tasks.MegabytesPerSecond, bytesPerSecond / (1024 * 1024));
            }

            if (bytesPerSecond >= 1024)
            {
                return string.Format(CultureInfo.CurrentCulture, L.Tasks.KilobytesPerSecond, bytesPerSecond / 1024);
            }

            return string.Format(CultureInfo.CurrentCulture, L.Tasks.BytesPerSecond, bytesPerSecond);
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024)
            {
                return string.Format(CultureInfo.CurrentCulture, L.Tasks.Gigabytes, bytes / (1024.0 * 1024 * 1024));
            }

            if (bytes >= 1024L * 1024)
            {
                return string.Format(CultureInfo.CurrentCulture, L.Tasks.Megabytes, bytes / (1024.0 * 1024));
            }

            if (bytes >= 1024)
            {
                return string.Format(CultureInfo.CurrentCulture, L.Tasks.Kilobytes, bytes / 1024.0);
            }

            return string.Format(CultureInfo.CurrentCulture, L.Tasks.Bytes, bytes);
        }
    }
}
