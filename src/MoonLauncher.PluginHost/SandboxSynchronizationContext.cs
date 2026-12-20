#nullable enable
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace MoonLauncher.PluginHost;

internal sealed class SandboxSynchronizationContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

    public override void Post(SendOrPostCallback d, object? state)
    {
        _queue.Add((d, state));
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (ReferenceEquals(Current, this))
        {
            d(state);
            return;
        }

        using var done = new ManualResetEventSlim();
        Exception? failure = null;
        _queue.Add((_ =>
        {
            try
            {
                d(state);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                done.Set();
            }
        }, null));
        done.Wait();
        if (failure != null)
        {
            throw new AggregateException(failure);
        }
    }

    public void Run()
    {
        SetSynchronizationContext(this);
        try
        {
            foreach ((SendOrPostCallback callback, object? state) in _queue.GetConsumingEnumerable())
            {
                callback(state);
            }
        }
        finally
        {
            SetSynchronizationContext(null);
        }
    }

    public void Complete()
    {
        _queue.CompleteAdding();
    }
}
