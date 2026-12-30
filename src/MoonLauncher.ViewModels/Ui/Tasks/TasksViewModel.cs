using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;

namespace MoonLauncher.ViewModels.Ui.Tasks
{
    public sealed class TasksViewModel : ViewModelBase, IDisposable
    {
        private readonly IUiDispatcher _dispatcher;
        private readonly ITaskService _service;
        private readonly IDialogService _dialogs;
        private readonly Dictionary<string, TaskRowViewModel> _rows =
            new Dictionary<string, TaskRowViewModel>(StringComparer.Ordinal);
        private TaskListFilter _filter;
        private bool _hasActiveTasks;
        private int _refreshPending;
        private int _disposed;

        public TasksViewModel(IUiDispatcher dispatcher, ITaskService service, IDialogService dialogs = null)
        {
            if (dispatcher == null)
            {
                throw new ArgumentNullException("dispatcher");
            }

            if (service == null)
            {
                throw new ArgumentNullException("service");
            }

            _dispatcher = dispatcher;
            _service = service;
            _dialogs = dialogs;
            Tasks = new ObservableCollection<TaskRowViewModel>();
            ActiveTasks = new ObservableCollection<TaskRowViewModel>();
            DrawerTasks = new ObservableCollection<TaskRowViewModel>();
            ShowAllCommand = new RelayCommand(() => Filter = TaskListFilter.All, null);
            ShowActiveCommand = new RelayCommand(() => Filter = TaskListFilter.Active, null);
            ShowHistoryCommand = new RelayCommand(() => Filter = TaskListFilter.History, null);
            ClearEndedCommand = new RelayCommand(() =>
            {
                _service.ClearEnded();
                RebuildRows();
            }, () => _service.GetHistory().Count != 0);
            RebuildRows();
            _service.Changed += OnServiceChanged;
            L.Changed += OnCultureChanged;
        }

        public event EventHandler HasActiveTasksChanged;

        public ObservableCollection<TaskRowViewModel> Tasks { get; private set; }

        public ObservableCollection<TaskRowViewModel> ActiveTasks { get; private set; }

        public ObservableCollection<TaskRowViewModel> DrawerTasks { get; private set; }

        public string Title
        {
            get { return L.Tasks.Title; }
        }

        public string Description
        {
            get { return L.Tasks.Description; }
        }

        public string AllFilterText
        {
            get { return L.Tasks.FilterAll; }
        }

        public string ActiveFilterText
        {
            get { return L.Tasks.FilterActive; }
        }

        public string HistoryFilterText
        {
            get { return L.Tasks.FilterHistory; }
        }

        public string ClearEndedText
        {
            get { return L.Tasks.ClearEnded; }
        }

        public string EmptyDrawerTitle
        {
            get { return L.Tasks.EmptyDrawerTitle; }
        }

        public string EmptyDrawerDesc
        {
            get { return L.Tasks.EmptyDrawerDesc; }
        }

        public string EmptyText
        {
            get
            {
                switch (Filter)
                {
                    case TaskListFilter.Active:
                        return L.Tasks.EmptyActive;
                    case TaskListFilter.History:
                        return L.Tasks.EmptyHistory;
                    default:
                        return L.Tasks.EmptyAll;
                }
            }
        }

        public string ActiveEmptyText
        {
            get { return L.Tasks.EmptyActiveDrawer; }
        }

        public bool IsEmpty
        {
            get { return Tasks.Count == 0; }
        }

        public bool IsActiveEmpty
        {
            get { return ActiveTasks.Count == 0; }
        }

        public bool HasActiveTasks
        {
            get { return _hasActiveTasks; }
            private set
            {
                if (_hasActiveTasks == value)
                {
                    return;
                }

                _hasActiveTasks = value;
                RaisePropertyChanged("HasActiveTasks");
                EventHandler handler = HasActiveTasksChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        public TaskListFilter Filter
        {
            get { return _filter; }
            set
            {
                if (_filter == value)
                {
                    return;
                }

                if (value != TaskListFilter.All
                    && value != TaskListFilter.Active
                    && value != TaskListFilter.History)
                {
                    throw new ArgumentOutOfRangeException("value");
                }

                _filter = value;
                RaisePropertyChanged("Filter");
                RaisePropertyChanged("IsAllSelected");
                RaisePropertyChanged("IsActiveSelected");
                RaisePropertyChanged("IsHistorySelected");
                RebuildRows();
            }
        }

        public bool IsAllSelected
        {
            get { return Filter == TaskListFilter.All; }
        }

        public bool IsActiveSelected
        {
            get { return Filter == TaskListFilter.Active; }
        }

        public bool IsHistorySelected
        {
            get { return Filter == TaskListFilter.History; }
        }

        public RelayCommand ShowAllCommand { get; private set; }

        public RelayCommand ShowActiveCommand { get; private set; }

        public RelayCommand ShowHistoryCommand { get; private set; }

        public RelayCommand ClearEndedCommand { get; private set; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _service.Changed -= OnServiceChanged;
            L.Changed -= OnCultureChanged;
            _rows.Clear();
            Tasks.Clear();
            ActiveTasks.Clear();
            DrawerTasks.Clear();
        }

        private void OnServiceChanged(object sender, EventArgs args)
        {
            if (Volatile.Read(ref _disposed) != 0
                || Interlocked.CompareExchange(ref _refreshPending, 1, 0) != 0)
            {
                return;
            }

            _dispatcher.Post(() =>
            {
                Interlocked.Exchange(ref _refreshPending, 0);
                if (Volatile.Read(ref _disposed) == 0)
                {
                    RebuildRows();
                }
            });
        }

        private void OnCultureChanged()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            _dispatcher.Post(() =>
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                RaisePropertyChanged(string.Empty);
                foreach (TaskRowViewModel row in _rows.Values)
                {
                    row.RefreshLocalized();
                }
            });
        }

        private void RebuildRows()
        {
            IReadOnlyList<TaskSnapshot> snapshots = _service.GetTasks();
            var visible = new List<TaskRowViewModel>(snapshots.Count);
            var drawer = new List<TaskRowViewModel>(snapshots.Count);
            var active = new List<TaskRowViewModel>();
            var retained = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < snapshots.Count; i++)
            {
                TaskSnapshot snapshot = snapshots[i];
                TaskRowViewModel row;
                if (!_rows.TryGetValue(snapshot.Id, out row))
                {
                    row = new TaskRowViewModel(_service, snapshot, _dialogs);
                    _rows.Add(snapshot.Id, row);
                }
                else
                {
                    row.Update(snapshot);
                }

                retained.Add(snapshot.Id);
                drawer.Add(row);
                if (snapshot.IsActive)
                {
                    active.Add(row);
                }

                if (Filter == TaskListFilter.All
                    || (Filter == TaskListFilter.Active && snapshot.IsActive)
                    || (Filter == TaskListFilter.History && !snapshot.IsActive))
                {
                    visible.Add(row);
                }
            }

            if (retained.Count != _rows.Count)
            {
                var removed = new List<string>();
                foreach (string id in _rows.Keys)
                {
                    if (!retained.Contains(id))
                    {
                        removed.Add(id);
                    }
                }

                for (int i = 0; i < removed.Count; i++)
                {
                    _rows.Remove(removed[i]);
                }
            }

            Synchronize(Tasks, visible);
            Synchronize(ActiveTasks, active);
            Synchronize(DrawerTasks, drawer);
            HasActiveTasks = active.Count != 0;
            RaisePropertyChanged("IsEmpty");
            RaisePropertyChanged("IsActiveEmpty");
            RaisePropertyChanged("EmptyText");
            RaisePropertyChanged("EmptyDrawerTitle");
            RaisePropertyChanged("EmptyDrawerDesc");
            ClearEndedCommand.RaiseCanExecuteChanged();
        }

        private static void Synchronize(
            ObservableCollection<TaskRowViewModel> collection,
            IList<TaskRowViewModel> desired)
        {
            for (int i = 0; i < desired.Count; i++)
            {
                if (i < collection.Count && ReferenceEquals(collection[i], desired[i]))
                {
                    continue;
                }

                int existing = collection.IndexOf(desired[i]);
                if (existing >= 0)
                {
                    collection.Move(existing, i);
                }
                else
                {
                    collection.Insert(i, desired[i]);
                }
            }

            while (collection.Count > desired.Count)
            {
                collection.RemoveAt(collection.Count - 1);
            }
        }
    }
}
