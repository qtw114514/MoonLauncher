using System;

namespace MoonLauncher.Core.Ui.Tasks
{
    public sealed class TaskSnapshot
    {
        internal TaskSnapshot(
            string id,
            string title,
            string detail,
            TaskState state,
            double progress,
            double speedBytesPerSecond,
            string error,
            bool isCancellationRequested,
            int attempt,
            DateTime createdAt,
            DateTime startedAt,
            DateTime? finishedAt,
            bool canPause,
            long receivedBytes,
            long totalBytes,
            string source)
        {
            Id = id;
            Title = title;
            Detail = detail;
            State = state;
            Progress = progress;
            SpeedBytesPerSecond = speedBytesPerSecond;
            Error = error;
            IsCancellationRequested = isCancellationRequested;
            Attempt = attempt;
            CreatedAt = createdAt;
            StartedAt = startedAt;
            FinishedAt = finishedAt;
            CanPause = canPause;
            ReceivedBytes = receivedBytes;
            TotalBytes = totalBytes;
            Source = source ?? string.Empty;
        }

        public string Id { get; private set; }

        public string Title { get; private set; }

        public string Detail { get; private set; }

        public TaskState State { get; private set; }

        public double Progress { get; private set; }

        public double SpeedBytesPerSecond { get; private set; }

        public string Error { get; private set; }

        public bool IsCancellationRequested { get; private set; }

        public int Attempt { get; private set; }

        public DateTime CreatedAt { get; private set; }

        public DateTime StartedAt { get; private set; }

        public DateTime? FinishedAt { get; private set; }

        public bool CanPause { get; private set; }

        public long ReceivedBytes { get; private set; }

        public long TotalBytes { get; private set; }

        public string Source { get; private set; }

        public bool IsActive
        {
            get { return State == TaskState.Running || State == TaskState.Queued || State == TaskState.Paused; }
        }
    }
}
