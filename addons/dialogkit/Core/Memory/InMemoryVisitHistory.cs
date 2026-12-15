using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>Dictionary-backed <see cref="IVisitHistory"/>.</summary>
public sealed class InMemoryVisitHistory : IVisitHistory, IExportableState<VisitSaveData>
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

    /// <inheritdoc />
    public VisitSaveData ExportState() => new(
        _visits.OrderBy(k => k.Key.Player, StringComparer.Ordinal).ThenBy(k => k.Key.Graph, StringComparer.Ordinal).ThenBy(k => k.Key.Node, StringComparer.Ordinal)
            .Select(k => new NodeVisitEntry(k.Key.Player, k.Key.Graph, k.Key.Node, k.Value)).ToList(),
        _chosen.OrderBy(k => k.Player, StringComparer.Ordinal).ThenBy(k => k.Graph, StringComparer.Ordinal).ThenBy(k => k.Option, StringComparer.Ordinal)
            .Select(k => new ChosenOptionEntry(k.Player, k.Graph, k.Option)).ToList());

    /// <inheritdoc />
    public void ImportState(VisitSaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _visits.Clear();
        _chosen.Clear();
        foreach (var e in data.Nodes) _visits[(e.PlayerId, e.GraphId, e.NodeId)] = e.Count;
        foreach (var e in data.Options) _chosen.Add((e.PlayerId, e.GraphId, e.OptionId));
    }
}
