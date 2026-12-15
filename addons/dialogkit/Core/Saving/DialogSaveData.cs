using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Plain, serializable copy of the dialog state: standing, quests, variables, visit history and, optionally, open
/// sessions. A part is null when it was not captured (the store is not exportable); restoring leaves such a part alone.
/// Write it with <c>DialogSaveJson</c> (DialogKit.Serialization).
/// </summary>
public sealed record DialogSaveData
{
    /// <summary>The format version written by this build.</summary>
    public const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;
    public StandingSaveData? Standing { get; init; }
    public QuestSaveData? Quests { get; init; }
    public VariableSaveData? Variables { get; init; }
    public VisitSaveData? Visits { get; init; }
    /// <summary>Snapshots of the sessions that were open when the state was captured.</summary>
    public IReadOnlyList<DialogSnapshot> Sessions { get; init; } = Array.Empty<DialogSnapshot>();
    /// <summary>Parts or entries that were not captured, with the reason. Informational; restoring ignores it.</summary>
    public IReadOnlyList<string> SkippedParts { get; init; } = Array.Empty<string>();
}

/// <summary>One standing value of a player towards a character or faction.</summary>
public sealed record StandingValue(string PlayerId, string Id, double Value);

public sealed record StandingSaveData(IReadOnlyList<StandingValue> Characters, IReadOnlyList<StandingValue> Factions);

public sealed record QuestStateEntry(string PlayerId, string QuestId, QuestState State);

public sealed record QuestObjectiveEntry(string PlayerId, string QuestId, string ObjectiveId);

public sealed record QuestSaveData(IReadOnlyList<QuestStateEntry> States, IReadOnlyList<QuestObjectiveEntry> Objectives);

/// <summary>A variable. <see cref="Value"/> is null, bool, long, double or string (see <see cref="SaveValues"/>).</summary>
public sealed record VariableEntry(VariableScope Scope, string Owner, string Name, object? Value);

public sealed record VariableSaveData(IReadOnlyList<VariableEntry> Entries);

public sealed record NodeVisitEntry(string PlayerId, string GraphId, string NodeId, int Count);

public sealed record ChosenOptionEntry(string PlayerId, string GraphId, string OptionId);

public sealed record VisitSaveData(IReadOnlyList<NodeVisitEntry> Nodes, IReadOnlyList<ChosenOptionEntry> Options);

/// <summary>What <see cref="DialogSaveState.Restore"/> hands back: sessions to resume and what could not be restored.</summary>
public sealed record DialogRestoreResult(IReadOnlyList<DialogSnapshot> Sessions, IReadOnlyList<string> SkippedParts);

/// <summary>
/// A store that can export its content as plain data and replace it from such data. Implement it on your own stores
/// so <see cref="DialogSaveState"/> includes them.
/// </summary>
/// <typeparam name="TData">One of the save data parts (<see cref="StandingSaveData"/>, <see cref="QuestSaveData"/>, <see cref="VariableSaveData"/>, <see cref="VisitSaveData"/>).</typeparam>
public interface IExportableState<TData>
{
    TData ExportState();
    /// <summary>Replaces the store's content with <paramref name="data"/>.</summary>
    void ImportState(TData data);
}

/// <summary>The value types a saved variable may have.</summary>
public static class SaveValues
{
    public static bool IsSupported(object? value) => value is null or bool or long or double or string;

    /// <summary>Returns the value as null/bool/long/double/string (other integer types become long, float becomes double).</summary>
    /// <exception cref="ArgumentException">The value has another type.</exception>
    public static object? Normalize(object? value, string description) => value switch
    {
        null or bool or long or double or string => value,
        int or short or sbyte or byte or ushort or uint => Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture),
        float f => (double)f,
        _ => throw new ArgumentException($"{description}: values of type {value.GetType().Name} cannot be saved; use null, bool, long, double or string."),
    };
}
