using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Ui.Widgets;

namespace MoonLauncher.Tests.ViewModels.Widgets
{
    internal sealed class FakeWidgetSettings : IWidgetSettings
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, object> _values = new Dictionary<string, object>(StringComparer.Ordinal);

        public event Action<string> Changed;

        public bool GetBool(string key, bool defaultValue)
        {
            lock (_gate)
            {
                object value;
                return _values.TryGetValue(key, out value) && value is bool ? (bool)value : defaultValue;
            }
        }

        public string GetString(string key, string defaultValue)
        {
            lock (_gate)
            {
                object value;
                return _values.TryGetValue(key, out value) && value is string ? (string)value : defaultValue;
            }
        }

        public void Set(string key, bool value)
        {
            lock (_gate)
            {
                _values[key] = value;
            }

            RaiseChanged(key);
        }

        public void Set(string key, string value)
        {
            lock (_gate)
            {
                _values[key] = value;
            }

            RaiseChanged(key);
        }

        private void RaiseChanged(string key)
        {
            var handler = Changed;
            if (handler != null)
            {
                handler(key);
            }
        }
    }

    internal sealed class QueuedDispatcher : IUiDispatcher
    {
        private readonly ConcurrentQueue<Action> _actions = new ConcurrentQueue<Action>();
        private int _uiThreadId = Thread.CurrentThread.ManagedThreadId;

        public bool IsUiThread
        {
            get { return Thread.CurrentThread.ManagedThreadId == _uiThreadId; }
        }

        public int PostedCount
        {
            get { return _actions.Count; }
        }

        public void Post(Action action)
        {
            _actions.Enqueue(action);
        }

        public void Send(Action action)
        {
            action();
        }

        public void Drain()
        {
            _uiThreadId = Thread.CurrentThread.ManagedThreadId;
            Action action;
            while (_actions.TryDequeue(out action))
            {
                action();
            }
        }
    }

    internal sealed class FakeInstallService : IInstallService
    {
        public readonly List<Tuple<VersionLoader, string, string, CancellationToken>> InstallCalls =
            new List<Tuple<VersionLoader, string, string, CancellationToken>>();

        public Func<VersionLoader, string, string, IProgress<InstallProgressInfo>, CancellationToken, Task> InstallHandler;

        public Task InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken)
        {
            InstallCalls.Add(Tuple.Create(loader, mcVersion, loaderVersion, cancellationToken));
            if (InstallHandler != null)
            {
                return InstallHandler(loader, mcVersion, loaderVersion, progress, cancellationToken);
            }

            return Task.CompletedTask;
        }

        public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
        {
            return Task.FromResult(new List<string>());
        }

        public Task DeleteVersionAsync(string versionId)
        {
            return Task.CompletedTask;
        }
    }

    internal sealed class FakePlaytimeSource : IPlaytimeSource
    {
        public readonly Dictionary<string, TimeSpan> Values = new Dictionary<string, TimeSpan>(StringComparer.Ordinal);
        public readonly List<string> Requests = new List<string>();

        public Task<TimeSpan> GetPlaytimeAsync(string versionId, CancellationToken cancellationToken)
        {
            Requests.Add(versionId);
            TimeSpan value;
            return Task.FromResult(Values.TryGetValue(versionId, out value) ? value : TimeSpan.Zero);
        }
    }
}
