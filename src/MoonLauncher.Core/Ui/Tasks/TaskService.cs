using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Ui.Tasks
{
    public sealed class TaskService : ITaskService
    {
        private readonly object _gate = new object();
        private readonly List<TaskEntry> _entries = new List<TaskEntry>();
        private readonly List<TaskEntry> _queue = new List<TaskEntry>();
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private int _runningCount;

        public TaskService()
            : this(new MoonLauncher.Core.Settings.Settings())
        {
        }

        public TaskService(MoonLauncher.Core.Settings.Settings settings)
        {
            _settings = settings;
        }

        public event EventHandler Changed;

        public IReadOnlyList<TaskSnapshot> GetTasks()
        {
            lock (_gate)
            {
                return Snapshots(_entries, TaskSelection.All);
            }
        }

        public IReadOnlyList<TaskSnapshot> GetActiveTasks()
        {
            lock (_gate)
            {
                return Snapshots(_entries, TaskSelection.Active);
            }
        }

        public IReadOnlyList<TaskSnapshot> GetHistory()
        {
            lock (_gate)
            {
                return Snapshots(_entries, TaskSelection.History);
            }
        }

        public string Start(string title, Func<TaskWorkContext, Task> work, string detail = null, bool pausable = true)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentException("Task title is required.", "title");
            }

            if (work == null)
            {
                throw new ArgumentNullException("work");
            }

            string id = Guid.NewGuid().ToString("N");
            DateTime now = DateTime.UtcNow;
            var entry = new TaskEntry(id, title, detail ?? string.Empty, work, now, pausable);
            entry.Control = new TaskWorkContext(this, id, entry.Attempt);
            List<TaskEntry> scheduled;
            lock (_gate)
            {
                _entries.Insert(0, entry);
                _queue.Add(entry);
                scheduled = ScheduleLocked();
            }

            NotifyChanged();
            Launch(scheduled);
            return id;
        }

        public bool Pause(string taskId)
        {
            List<TaskEntry> scheduled = null;
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null
                    || (entry.State != TaskState.Running && entry.State != TaskState.Queued)
                    || entry.IsCancellationRequested
                    || !entry.CanPause)
                {
                    return false;
                }

                if (entry.HasSlot)
                {
                    entry.HasSlot = false;
                    _runningCount--;
                    _queue.Add(entry);
                    scheduled = ScheduleLocked();
                }

                entry.State = TaskState.Paused;
                entry.SpeedBytesPerSecond = 0;
                entry.Control.Pause();
            }

            NotifyChanged();
            Launch(scheduled);
            return true;
        }

        public bool Resume(string taskId)
        {
            List<TaskEntry> scheduled;
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null
                    || entry.State != TaskState.Paused
                    || entry.IsCancellationRequested)
                {
                    return false;
                }

                entry.State = TaskState.Queued;
                scheduled = ScheduleLocked();
            }

            NotifyChanged();
            Launch(scheduled);
            return true;
        }

        public bool Cancel(string taskId)
        {
            TaskWorkContext control;
            bool dispose = false;
            List<TaskEntry> scheduled = null;
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null || !IsActive(entry.State) || entry.IsCancellationRequested)
                {
                    return false;
                }

                entry.IsCancellationRequested = true;
                entry.SpeedBytesPerSecond = 0;
                control = entry.Control;
                if (!entry.IsExecuting)
                {
                    if (entry.HasSlot)
                    {
                        entry.HasSlot = false;
                        _runningCount--;
                    }

                    _queue.Remove(entry);
                    entry.State = TaskState.Cancelled;
                    entry.Detail = L.Tasks.CancelledDetail;
                    entry.Error = null;
                    entry.FinishedAt = DateTime.UtcNow;
                    dispose = true;
                    scheduled = ScheduleLocked();
                }
            }

            try
            {
                control.Cancel();
                if (dispose)
                {
                    control.Dispose();
                }
            }
            catch (ObjectDisposedException)
            {
            }

            NotifyChanged();
            Launch(scheduled);
            return true;
        }

        public bool Retry(string taskId)
        {
            List<TaskEntry> scheduled;
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null
                    || (entry.State != TaskState.Failed && entry.State != TaskState.Cancelled))
                {
                    return false;
                }

                entry.Attempt++;
                entry.State = TaskState.Queued;
                entry.Detail = L.Tasks.Retrying;
                entry.Progress = 0;
                entry.SpeedBytesPerSecond = 0;
                entry.ReceivedBytes = -1;
                entry.TotalBytes = -1;
                entry.Source = string.Empty;
                entry.Error = null;
                entry.IsCancellationRequested = false;
                entry.IsExecuting = false;
                entry.HasSlot = false;
                entry.StartedAt = DateTime.UtcNow;
                entry.FinishedAt = null;
                entry.Control = new TaskWorkContext(this, entry.Id, entry.Attempt);
                _queue.Add(entry);
                scheduled = ScheduleLocked();
            }

            NotifyChanged();
            Launch(scheduled);
            return true;
        }

        public int ClearEnded()
        {
            int removed;
            lock (_gate)
            {
                removed = _entries.RemoveAll(entry => !IsActive(entry.State));
            }

            if (removed != 0)
            {
                NotifyChanged();
            }

            return removed;
        }

        internal void ReportProgress(
            string taskId,
            int attempt,
            double progress,
            double speedBytesPerSecond,
            string detail)
        {
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null || entry.Attempt != attempt || !IsActive(entry.State))
                {
                    return;
                }

                entry.Progress = progress;
                entry.SpeedBytesPerSecond = speedBytesPerSecond;
                if (detail != null)
                {
                    entry.Detail = detail;
                }
            }

            NotifyChanged();
        }

        internal void ReportDownloadProgress(
            string taskId,
            int attempt,
            long receivedBytes,
            long totalBytes,
            string source)
        {
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null || entry.Attempt != attempt || !IsActive(entry.State))
                {
                    return;
                }

                entry.ReceivedBytes = Math.Max(-1, receivedBytes);
                entry.TotalBytes = Math.Max(-1, totalBytes);
                if (source != null)
                {
                    entry.Source = source;
                }
            }

            NotifyChanged();
        }

        internal void ReportDetail(string taskId, int attempt, string detail)
        {
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null || entry.Attempt != attempt || !IsActive(entry.State))
                {
                    return;
                }

                entry.Detail = detail;
            }

            NotifyChanged();
        }

        private List<TaskEntry> ScheduleLocked()
        {
            var scheduled = new List<TaskEntry>();
            int maxTasks = _settings == null ? 3 : _settings.GetInt("download.maxTasks", 3);
            maxTasks = Math.Max(1, Math.Min(8, maxTasks));
            int index = 0;
            while (_runningCount < maxTasks && index < _queue.Count)
            {
                TaskEntry entry = _queue[index];
                if (entry.State != TaskState.Queued)
                {
                    index++;
                    continue;
                }

                _queue.RemoveAt(index);
                entry.State = TaskState.Running;
                entry.HasSlot = true;
                if (!entry.IsExecuting)
                {
                    entry.StartedAt = DateTime.UtcNow;
                }

                _runningCount++;
                scheduled.Add(entry);
            }

            return scheduled;
        }

        private void Launch(List<TaskEntry> entries)
        {
            if (entries == null)
            {
                return;
            }

            foreach (TaskEntry entry in entries)
            {
                TaskWorkContext control;
                lock (_gate)
                {
                    if (entry.State != TaskState.Running)
                    {
                        continue;
                    }

                    entry.Control.Resume();
                    if (entry.IsExecuting)
                    {
                        continue;
                    }

                    entry.IsExecuting = true;
                    control = entry.Control;
                }

                Task.Run(() => RunAsync(entry, control));
            }
        }

        private async Task RunAsync(TaskEntry entry, TaskWorkContext control)
        {
            try
            {
                await entry.Work(control).ConfigureAwait(false);
                control.Checkpoint();
                Finish(entry, control, TaskState.Completed, null);
            }
            catch (OperationCanceledException) when (control.CancellationToken.IsCancellationRequested)
            {
                Finish(entry, control, TaskState.Cancelled, null);
            }
            catch (Exception ex)
            {
                Finish(entry, control, TaskState.Failed, ex);
            }
            finally
            {
                control.Dispose();
            }
        }

        private void Finish(TaskEntry entry, TaskWorkContext control, TaskState state, Exception error)
        {
            List<TaskEntry> scheduled;
            lock (_gate)
            {
                if (!ReferenceEquals(entry.Control, control) || !IsActive(entry.State))
                {
                    return;
                }

                if (state == TaskState.Completed && entry.IsCancellationRequested)
                {
                    state = TaskState.Cancelled;
                }

                if (entry.HasSlot)
                {
                    entry.HasSlot = false;
                    _runningCount--;
                }

                _queue.Remove(entry);
                entry.State = state;
                entry.SpeedBytesPerSecond = 0;
                entry.FinishedAt = DateTime.UtcNow;
                if (state == TaskState.Completed)
                {
                    entry.Work = null;
                    entry.Progress = 100;
                    entry.Error = null;
                }
                else if (state == TaskState.Cancelled)
                {
                    entry.Detail = L.Tasks.CancelledDetail;
                    entry.Error = null;
                }
                else
                {
                    entry.Error = error == null ? string.Empty : error.Message;
                    if (string.IsNullOrEmpty(entry.Error))
                    {
                        entry.Error = L.Tasks.FailedDetail;
                    }

                    entry.Detail = entry.Error;
                }

                scheduled = ScheduleLocked();
            }

            NotifyChanged();
            Launch(scheduled);
        }

        private TaskEntry Find(string taskId)
        {
            if (taskId == null)
            {
                return null;
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Id == taskId)
                {
                    return _entries[i];
                }
            }

            return null;
        }

        private void NotifyChanged()
        {
            EventHandler handler = Changed;
            if (handler == null)
            {
                return;
            }

            Delegate[] subscribers = handler.GetInvocationList();
            for (int i = 0; i < subscribers.Length; i++)
            {
                try
                {
                    ((EventHandler)subscribers[i])(this, EventArgs.Empty);
                }
                catch
                {
                }
            }
        }

        private static TaskSnapshot[] Snapshots(List<TaskEntry> entries, TaskSelection selection)
        {
            var snapshots = new List<TaskSnapshot>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                TaskEntry entry = entries[i];
                bool active = IsActive(entry.State);
                if ((selection == TaskSelection.Active && !active)
                    || (selection == TaskSelection.History && active))
                {
                    continue;
                }

                snapshots.Add(entry.Snapshot());
            }

            return snapshots.ToArray();
        }

        private static bool IsActive(TaskState state)
        {
            return state == TaskState.Running || state == TaskState.Paused || state == TaskState.Queued;
        }

        private enum TaskSelection
        {
            All,
            Active,
            History
        }

        private sealed class TaskEntry
        {
            public TaskEntry(string id, string title, string detail, Func<TaskWorkContext, Task> work, DateTime now,
            bool canPause)
            {
                Id = id;
                Title = title;
                Detail = detail;
                Work = work;
                State = TaskState.Queued;
                Attempt = 1;
                CreatedAt = now;
                StartedAt = now;
                CanPause = canPause;
                ReceivedBytes = -1;
                TotalBytes = -1;
                Source = string.Empty;
            }

            public string Id { get; private set; }

            public string Title { get; private set; }

            public string Detail { get; set; }

            public Func<TaskWorkContext, Task> Work { get; set; }

            public TaskWorkContext Control { get; set; }

            public TaskState State { get; set; }

            public double Progress { get; set; }

            public double SpeedBytesPerSecond { get; set; }

            public long ReceivedBytes { get; set; }

            public long TotalBytes { get; set; }

            public string Source { get; set; }

            public string Error { get; set; }

            public bool IsCancellationRequested { get; set; }

            public bool CanPause { get; set; }

            public bool IsExecuting { get; set; }

            public bool HasSlot { get; set; }

            public int Attempt { get; set; }

            public DateTime CreatedAt { get; private set; }

            public DateTime StartedAt { get; set; }

            public DateTime? FinishedAt { get; set; }

            public TaskSnapshot Snapshot()
            {
                return new TaskSnapshot(
                    Id,
                    Title,
                    Detail,
                    State,
                    Progress,
                    SpeedBytesPerSecond,
                    Error,
                    IsCancellationRequested,
                    Attempt,
                    CreatedAt,
                    StartedAt,
                    FinishedAt,
                    CanPause,
                    ReceivedBytes,
                    TotalBytes,
                    Source);
            }
        }
    }
}
