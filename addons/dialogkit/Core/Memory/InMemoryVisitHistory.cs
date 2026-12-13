using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>Dictionary-backed <see cref="IVisitHistory"/>.</summary>
public sealed class InMemoryVisitHistory : IVisitHistory
{
    private readonly Dictionary<(string Player, string Graph, string Node), int> _visits = new();
    private readonly HashSet<(string Player, string Graph, string Option)> _chosen = new();

    /// <inheritdoc />
    public int GetVisitCount(string playerId, string graphId, string nodeId) =>
        _visits.GetValueOrDefault((playerId, graphId, nodeId));

    /// <inheritdoc />
    public void RecordVisit(string playerId, string graphId, string nodeId)
    {
        var key = (playerId, graphId, nodeId);
        _visits[key] = _visits.GetValueOrDefault(key) + 1;
    }

    /// <inheritdoc />
    public bool WasOptionChosen(string playerId, string graphId, string optionId) =>
        _chosen.Contains((playerId, graphId, optionId));

    /// <inheritdoc />
    public void RecordOptionChosen(string playerId, string graphId, string optionId) =>
        _chosen.Add((playerId, graphId, optionId));
}
