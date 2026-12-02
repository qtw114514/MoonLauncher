using System;
using System.Threading;

namespace MoonLauncher.Core.Ui.Tasks
{
    public sealed class TaskWorkContext
    {
        private readonly TaskService _service;
        private readonly CancellationTokenSource _cancellation;
        private readonly ManualResetEventSlim _resume;
        private int _disposed;

        internal TaskWorkContext(TaskService service, string taskId, int attempt)
        {
            _service = service;
            TaskId = taskId;
            Attempt = attempt;
            _cancellation = new CancellationTokenSource();
            _resume = new ManualResetEventSlim(true);
        }

        public string TaskId { get; private set; }

        public int Attempt { get; private set; }

        public CancellationToken CancellationToken
        {
            get { return _cancellation.Token; }
        }

        public bool IsPauseRequested
        {
            get { return !_resume.IsSet; }
        }

        public bool IsCancellationRequested
        {
            get { return _cancellation.IsCancellationRequested; }
        }

        public void Checkpoint()
        {
            CancellationToken.ThrowIfCancellationRequested();
            _resume.Wait(CancellationToken);
            CancellationToken.ThrowIfCancellationRequested();
        }

        public void ReportProgress(double progress)
        {
            ReportProgress(progress, 0, null);
        }

        public void ReportProgress(double progress, double speedBytesPerSecond)
        {
            ReportProgress(progress, speedBytesPerSecond, null);
        }

        public void ReportProgress(double progress, double speedBytesPerSecond, string detail)
        {
            if (double.IsNaN(progress) || double.IsInfinity(progress))
            {
                throw new ArgumentOutOfRangeException("progress");
            }

            if (double.IsNaN(speedBytesPerSecond) || double.IsInfinity(speedBytesPerSecond))
            {
                throw new ArgumentOutOfRangeException("speedBytesPerSecond");
            }

            _service.ReportProgress(
                TaskId,
                Attempt,
                Math.Max(0, Math.Min(100, progress)),
                Math.Max(0, speedBytesPerSecond),
                detail);
        }

        public void ReportProgress(
            double progress,
            double speedBytesPerSecond,
            string detail,
            long receivedBytes,
            long totalBytes,
            string source)
        {
            ReportProgress(progress, speedBytesPerSecond, detail);
            _service.ReportDownloadProgress(TaskId, Attempt, receivedBytes, totalBytes, source);
        }

        public void ReportDetail(string detail)
        {
            _service.ReportDetail(TaskId, Attempt, detail ?? string.Empty);
        }

        internal void Pause()
        {
            _resume.Reset();
        }

        internal void Resume()
        {
            _resume.Set();
        }

        internal void Cancel()
        {
            _cancellation.Cancel();
        }

        internal void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _resume.Dispose();
            _cancellation.Dispose();
        }
    }
}
