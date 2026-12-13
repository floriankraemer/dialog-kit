using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Records every event published on a bus, in order. Handy for tests, previews and MCP simulation.
/// Dispose to stop recording.
/// </summary>
public sealed class EventLog : IDisposable
{
    private readonly List<DialogEvent> _events = new();
    private readonly IDisposable _subscription;

    /// <param name="bus">The bus to listen on (all events).</param>
    public EventLog(IDialogEventBus bus)
    {
        ArgumentNullException.ThrowIfNull(bus);
        _subscription = bus.Subscribe(null, e => _events.Add(e));
    }

    /// <summary>Recorded events, oldest first.</summary>
    public IReadOnlyList<DialogEvent> Events => _events;

    /// <summary>Names of the recorded events, oldest first.</summary>
    public IReadOnlyList<string> Names
    {
        get
        {
            var names = new List<string>(_events.Count);
            foreach (var e in _events) names.Add(e.Name);
            return names;
        }
    }

    /// <summary>Stops recording. Safe to call more than once.</summary>
    public void Dispose() => _subscription.Dispose();
}
