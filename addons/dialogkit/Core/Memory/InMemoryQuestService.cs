using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>
/// Dictionary-backed <see cref="IQuestService"/> for prototypes and tests. Unknown quests are
/// <see cref="QuestState.NotStarted"/>. <see cref="Start"/> and <see cref="Advance"/> only move NotStarted to Active,
/// so finished quests are never reopened.
/// </summary>
public sealed class InMemoryQuestService : IQuestService, IExportableState<QuestSaveData>
{
    private readonly Dictionary<(string Player, string Quest), QuestState> _states = new();
    private readonly HashSet<(string Player, string Quest, string Objective)> _completedObjectives = new();

    /// <inheritdoc />
    public QuestState GetState(string playerId, string questId) =>
        _states.GetValueOrDefault((playerId, questId), QuestState.NotStarted);

    /// <inheritdoc />
    public bool IsObjectiveComplete(string playerId, string questId, string objectiveId) =>
        _completedObjectives.Contains((playerId, questId, objectiveId));

    /// <inheritdoc />
    public void Start(string playerId, string questId) => ActivateIfNotStarted(playerId, questId);

    /// <inheritdoc />
    public void Advance(string playerId, string questId, string? objectiveId)
    {
        if (objectiveId is not null) _completedObjectives.Add((playerId, questId, objectiveId));
        ActivateIfNotStarted(playerId, questId);
    }

    /// <inheritdoc />
    public void Complete(string playerId, string questId) => Set(playerId, questId, QuestState.Completed);

    /// <inheritdoc />
    public void Fail(string playerId, string questId) => Set(playerId, questId, QuestState.Failed);

    /// <summary>Sets a quest state directly (setup for previews and tests).</summary>
    public void Set(string playerId, string questId, QuestState state) =>
        _states[(playerId, questId)] = state;

    /// <summary>Marks an objective complete or incomplete directly (setup for previews and tests).</summary>
    public void SetObjective(string playerId, string questId, string objectiveId, bool complete)
    {
        var key = (playerId, questId, objectiveId);
        if (complete) _completedObjectives.Add(key);
        else _completedObjectives.Remove(key);
    }

    private void ActivateIfNotStarted(string playerId, string questId)
    {
        if (GetState(playerId, questId) == QuestState.NotStarted) Set(playerId, questId, QuestState.Active);
    }

    /// <inheritdoc />
    public QuestSaveData ExportState() => new(
        _states.OrderBy(k => k.Key.Player, StringComparer.Ordinal).ThenBy(k => k.Key.Quest, StringComparer.Ordinal)
            .Select(k => new QuestStateEntry(k.Key.Player, k.Key.Quest, k.Value)).ToList(),
        _completedObjectives.OrderBy(k => k.Player, StringComparer.Ordinal).ThenBy(k => k.Quest, StringComparer.Ordinal).ThenBy(k => k.Objective, StringComparer.Ordinal)
            .Select(k => new QuestObjectiveEntry(k.Player, k.Quest, k.Objective)).ToList());

    /// <inheritdoc />
    public void ImportState(QuestSaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _states.Clear();
        _completedObjectives.Clear();
        foreach (var e in data.States) _states[(e.PlayerId, e.QuestId)] = e.State;
        foreach (var e in data.Objectives) _completedObjectives.Add((e.PlayerId, e.QuestId, e.ObjectiveId));
    }
}
