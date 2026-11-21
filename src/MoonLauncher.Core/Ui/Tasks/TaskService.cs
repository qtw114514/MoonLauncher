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
            lock (_gate)
            {
                _entries.Insert(0, entry);
            }

            NotifyChanged();
            StartWork(entry, entry.Control);
            return id;
        }

        public bool Pause(string taskId)
        {
            TaskWorkContext control;
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null
                    || entry.State != TaskState.Running
                    || entry.IsCancellationRequested
                    || !entry.CanPause)
                {
                    return false;
                }

                entry.State = TaskState.Paused;
                entry.SpeedBytesPerSecond = 0;
                control = entry.Control;
                control.Pause();
            }

            NotifyChanged();
            return true;
        }

        public bool Resume(string taskId)
        {
            TaskWorkContext control;
            lock (_gate)
            {
                TaskEntry entry = Find(taskId);
                if (entry == null
                    || entry.State != TaskState.Paused
                    || entry.IsCancellationRequested)
                {
                    return false;
                }

                entry.State = TaskState.Running;
                control = entry.Control;
                control.Resume();
            }

            NotifyChanged();
            return true;
        }

        public bool Cancel(string taskId)
        {
            TaskWorkContext control;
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
            }

            try
            {
                control.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 工作完成后的释放与取消请求存在竞态
            }

            NotifyChanged();
            return true;
        }

        public bool Retry(string taskId)
        {
            TaskEntry entry;
            TaskWorkContext control;
            lock (_gate)
            {
                entry = Find(taskId);
                if (entry == null
                    || (entry.State != TaskState.Failed && entry.State != TaskState.Cancelled))
                {
                    return false;
                }

                entry.Attempt++;
                entry.State = TaskState.Running;
                entry.Detail = L.Tasks.Retrying;
                entry.Progress = 0;
                entry.SpeedBytesPerSecond = 0;
                entry.Error = null;
                entry.IsCancellationRequested = false;
                entry.StartedAt = DateTime.UtcNow;
                entry.FinishedAt = null;
                control = new TaskWorkContext(this, entry.Id, entry.Attempt);
                entry.Control = control;
            }

            NotifyChanged();
            StartWork(entry, control);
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

        private void StartWork(TaskEntry entry, TaskWorkContext control)
        {
            Task.Run(() => RunAsync(entry, control));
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

                entry.State = state;
                entry.SpeedBytesPerSecond = 0;
                entry.FinishedAt = DateTime.UtcNow;
                if (state == TaskState.Completed)
                {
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
            }

            NotifyChanged();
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
            return state == TaskState.Running || state == TaskState.Paused;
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
                State = TaskState.Running;
                Attempt = 1;
                CreatedAt = now;
                StartedAt = now;
                CanPause = canPause;
            }

            public string Id { get; private set; }

            public string Title { get; private set; }

            public string Detail { get; set; }

            public Func<TaskWorkContext, Task> Work { get; private set; }

            public TaskWorkContext Control { get; set; }

            public TaskState State { get; set; }

            public double Progress { get; set; }

            public double SpeedBytesPerSecond { get; set; }

            public string Error { get; set; }

            public bool IsCancellationRequested { get; set; }

            public bool CanPause { get; set; }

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
                    CanPause);
            }
        }
    }
}
