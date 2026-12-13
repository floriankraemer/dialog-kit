using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Default <see cref="IDialogEngine"/>. Subscribes the registry's event listeners to the event bus on construction
/// and removes them on <see cref="Dispose"/>.
/// </summary>
public sealed class DialogEngine : IDialogEngine, IDisposable
{
    private readonly List<IDisposable> _subscriptions = new();

    public DialogEngine(DialogServices services)
    {
        Services = services ?? throw new ArgumentNullException(nameof(services));
        foreach (var (name, listener) in services.Registry.EventListeners)
            _subscriptions.Add(services.Events.Subscribe(name, listener));
    }

    /// <inheritdoc />
    public DialogServices Services { get; }

    /// <inheritdoc />
    public IDialogSession CreateSession(string playerId, string graphId, string locale, string? characterId = null)
    {
        var graph = Services.Content.GetGraph(graphId) ?? throw new DialogException($"Unknown dialog graph '{graphId}'.");
        var character = ResolveCharacter(characterId ?? graph.CharacterId);
        return new DialogSession(Services, Guid.NewGuid().ToString("N"), playerId, graph, character, locale);
    }

    /// <inheritdoc />
    public IDialogSession CreateSessionForCharacter(string playerId, string characterId, string locale)
    {
        var character = ResolveCharacter(characterId)!;
        var graphId = character.DefaultDialogId ?? throw new DialogException($"Character '{characterId}' has no default dialog.");
        return CreateSession(playerId, graphId, locale, characterId);
    }

    /// <inheritdoc />
    public IDialogSession Restore(DialogSnapshot snapshot)
    {
        var graph = Services.Content.GetGraph(snapshot.GraphId) ?? throw new DialogException($"Unknown dialog graph '{snapshot.GraphId}'.");
        var character = ResolveCharacter(snapshot.CharacterId);
        return DialogSession.Restore(Services, snapshot, graph, character);
    }

    /// <summary>Unsubscribes the registry listeners.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
        _subscriptions.Clear();
    }

    private CharacterDef? ResolveCharacter(string? id) =>
        id is null ? null : Services.Content.GetCharacter(id) ?? throw new DialogException($"Unknown character '{id}'.");
}
