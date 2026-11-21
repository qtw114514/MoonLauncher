using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class WidgetHostViewModel : ViewModelBase, IDisposable
    {
        private readonly IUiDispatcher _dispatcher;
        private readonly IWidgetSettings _settings;
        private readonly WidgetRegistry _registry;
        private readonly Func<DateTime> _now;
        private readonly object _gate = new object();
        private List<ScheduledWidget> _scheduled = new List<ScheduledWidget>();
        private Timer _timer;
        private int _tickRunning;
        private int _rebuildPending;
        private int _disposed;

        public WidgetHostViewModel(
            IUiDispatcher dispatcher,
            IWidgetSettings settings,
            WidgetRegistry registry)
            : this(dispatcher, settings, registry, null)
        {
        }

        public WidgetHostViewModel(
            IUiDispatcher dispatcher,
            IWidgetSettings settings,
            WidgetRegistry registry,
            Func<DateTime> now)
        {
            if (dispatcher == null)
            {
                throw new ArgumentNullException("dispatcher");
            }

            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            if (registry == null)
            {
                throw new ArgumentNullException("registry");
            }

            _dispatcher = dispatcher;
            _settings = settings;
            _registry = registry;
            _now = now ?? (() => DateTime.Now);
            Widgets = new ObservableCollection<WidgetCore>();
            RebuildWidgets();
            _settings.Changed += OnSettingsChanged;
            L.Changed += OnCultureChanged;
            _timer = new Timer(OnTimer, null, 1000, 1000);
        }

        public ObservableCollection<WidgetCore> Widgets { get; private set; }

        public bool HasWidgets
        {
            get { return Widgets.Count != 0; }
        }

        public async Task TickAsync()
        {
            if (Volatile.Read(ref _disposed) != 0
                || Interlocked.CompareExchange(ref _tickRunning, 1, 0) != 0)
            {
                return;
            }

            try
            {
                DateTime now = _now();
                var due = new List<WidgetCore>();
                lock (_gate)
                {
                    if (_disposed != 0)
                    {
                        return;
                    }

                    for (int i = 0; i < _scheduled.Count; i++)
                    {
                        ScheduledWidget scheduled = _scheduled[i];
                        if (now < scheduled.NextTick)
                        {
                            continue;
                        }

                        scheduled.NextTick = now.Add(scheduled.Widget.Interval);
                        due.Add(scheduled.Widget);
                    }
                }

                var tasks = new List<Task>(due.Count);
                for (int i = 0; i < due.Count; i++)
                {
                    tasks.Add(due[i].TickAsync());
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Exchange(ref _tickRunning, 0);
            }
        }

        public void Dispose()
        {
            List<WidgetCore> old;
            lock (_gate)
            {
                if (_disposed != 0)
                {
                    return;
                }

                _disposed = 1;
                old = WidgetsOf(_scheduled);
                _scheduled = new List<ScheduledWidget>();
            }

            _settings.Changed -= OnSettingsChanged;
            L.Changed -= OnCultureChanged;
            Timer timer = _timer;
            _timer = null;
            if (timer != null)
            {
                timer.Dispose();
            }

            for (int i = 0; i < old.Count; i++)
            {
                old[i].Changed -= OnWidgetChanged;
            }

            Widgets.Clear();
            RaisePropertyChanged("Widgets");
            RaisePropertyChanged("HasWidgets");
        }

        private void RebuildWidgets()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            IList<WidgetCore> enabled = _registry.CreateEnabled();
            List<WidgetCore> old;
            DateTime now = _now();
            lock (_gate)
            {
                if (_disposed != 0)
                {
                    return;
                }

                old = WidgetsOf(_scheduled);
                var scheduled = new List<ScheduledWidget>(enabled.Count);
                for (int i = 0; i < enabled.Count; i++)
                {
                    scheduled.Add(new ScheduledWidget(enabled[i], now));
                }

                _scheduled = scheduled;
            }

            for (int i = 0; i < old.Count; i++)
            {
                old[i].Changed -= OnWidgetChanged;
            }

            Widgets.Clear();
            for (int i = 0; i < enabled.Count; i++)
            {
                enabled[i].Changed += OnWidgetChanged;
                Widgets.Add(enabled[i]);
            }

            RaisePropertyChanged("Widgets");
            RaisePropertyChanged("HasWidgets");
        }

        private void OnSettingsChanged(string key)
        {
            if (key != null && !key.StartsWith("widgets.", StringComparison.Ordinal))
            {
                return;
            }

            if (Volatile.Read(ref _disposed) != 0
                || Interlocked.CompareExchange(ref _rebuildPending, 1, 0) != 0)
            {
                return;
            }

            _dispatcher.Post(() =>
            {
                Interlocked.Exchange(ref _rebuildPending, 0);
                RebuildWidgets();
            });
        }

        private void OnWidgetChanged(object sender, EventArgs args)
        {
            WidgetCore widget = sender as WidgetCore;
            if (widget == null || Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            _dispatcher.Post(() =>
            {
                if (Volatile.Read(ref _disposed) != 0 || !Contains(widget))
                {
                    return;
                }

                widget.RefreshView();
                RaisePropertyChanged("Widgets");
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
                List<WidgetCore> widgets;
                lock (_gate)
                {
                    if (_disposed != 0)
                    {
                        return;
                    }

                    widgets = WidgetsOf(_scheduled);
                }

                for (int i = 0; i < widgets.Count; i++)
                {
                    widgets[i].RefreshView();
                }
            });
        }

        private bool Contains(WidgetCore widget)
        {
            lock (_gate)
            {
                for (int i = 0; i < _scheduled.Count; i++)
                {
                    if (ReferenceEquals(_scheduled[i].Widget, widget))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void OnTimer(object state)
        {
            TickAsync().ContinueWith(
                ObserveFault,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }

        private static void ObserveFault(Task task)
        {
            var ignored = task.Exception;
        }

        private static List<WidgetCore> WidgetsOf(List<ScheduledWidget> scheduled)
        {
            var widgets = new List<WidgetCore>(scheduled.Count);
            for (int i = 0; i < scheduled.Count; i++)
            {
                widgets.Add(scheduled[i].Widget);
            }

            return widgets;
        }

        private sealed class ScheduledWidget
        {
            public ScheduledWidget(WidgetCore widget, DateTime nextTick)
            {
                Widget = widget;
                NextTick = nextTick;
            }

            public WidgetCore Widget { get; private set; }

            public DateTime NextTick { get; set; }
        }
    }
}
