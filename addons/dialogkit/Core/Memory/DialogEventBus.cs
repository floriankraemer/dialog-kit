using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace DialogKit.Core;

/// <summary>
/// Synchronous <see cref="IDialogEventBus"/>. Handlers run in subscription order on the publishing thread.
/// A handler disposed during a publish is skipped if it has not run yet. Handler exceptions do not stop the
/// publish: all handlers run, then one <see cref="AggregateException"/> carries every error.
/// </summary>
public sealed class DialogEventBus : IDialogEventBus
{
    private readonly object _gate = new();
    private readonly List<Subscription> _subscriptions = new();

    /// <inheritdoc />
    public void Publish(DialogEvent e)
    {
        Subscription[] snapshot;
        lock (_gate) snapshot = _subscriptions.ToArray();

        List<Exception>? errors = null;
        foreach (var subscription in snapshot)
        {
            if (!subscription.IsActive || !subscription.Matches(e.Name)) continue;
            try
            {
                subscription.Handler(e);
            }
            catch (Exception ex)
            {
                (errors ??= new List<Exception>()).Add(ex);
            }
        }

        if (errors is not null) throw new AggregateException(errors);
    }

    /// <inheritdoc />
    public IDisposable Subscribe(string? name, Action<DialogEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscription = new Subscription(this, name, handler);
        lock (_gate) _subscriptions.Add(subscription);
        return subscription;
    }

    private void Remove(Subscription subscription)
    {
        lock (_gate) _subscriptions.Remove(subscription);
    }

    private sealed class Subscription : IDisposable
    {
        private readonly DialogEventBus _bus;
        private readonly string? _name;
        private int _disposed;

        public Subscription(DialogEventBus bus, string? name, Action<DialogEvent> handler)
        {
            _bus = bus;
            _name = name;
            Handler = handler;
        }

        public Action<DialogEvent> Handler { get; }

        public bool IsActive => Volatile.Read(ref _disposed) == 0;

        public bool Matches(string eventName) => _name is null || _name == eventName;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) _bus.Remove(this);
        }
    }
}
