using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>
/// Captures and restores the dialog state held by <see cref="DialogServices"/>. Stores that do not implement
/// <see cref="IExportableState{TData}"/> (for example a game's own quest system) are skipped and reported.
/// </summary>
public static class DialogSaveState
{
    public const string StandingPart = "standing";
    public const string QuestsPart = "quests";
    public const string VariablesPart = "variables";
    public const string VisitsPart = "visits";

    /// <summary>Copies the state of every exportable store. Started sessions in <paramref name="sessions"/> are saved as snapshots.</summary>
    public static DialogSaveData Capture(DialogServices services, IEnumerable<IDialogSession>? sessions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var skipped = new List<string>();
        var snapshots = new List<DialogSnapshot>();
        foreach (var s in sessions ?? Array.Empty<IDialogSession>())
        {
            if (s.Current is null) skipped.Add($"session {s.SessionId} (not started)");
            else snapshots.Add(s.Snapshot());
        }

        return new DialogSaveData
        {
            Standing = Export(StandingStore(services), StandingPart, skipped),
            Quests = Export(services.Quests as IExportableState<QuestSaveData>, QuestsPart, skipped),
            Variables = Export(services.Variables as IExportableState<VariableSaveData>, VariablesPart, skipped),
            Visits = Export(services.Visits as IExportableState<VisitSaveData>, VisitsPart, skipped),
            Sessions = snapshots,
            SkippedParts = skipped,
        };
    }

    /// <summary>
    /// Replaces the content of every exportable store with the saved parts. Parts missing in <paramref name="data"/>
    /// leave the store alone. Returns the session snapshots to resume with <see cref="IDialogEngine.Restore"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">The data has a newer format than this build reads.</exception>
    public static DialogRestoreResult Restore(DialogServices services, DialogSaveData data)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(data);
        if (data.Format > DialogSaveData.CurrentFormat || data.Format < 1)
            throw new NotSupportedException($"Save data format {data.Format} is not supported (this version reads format {DialogSaveData.CurrentFormat}).");

        var skipped = new List<string>();
        Import(StandingStore(services), data.Standing, StandingPart, skipped);
        Import(services.Quests as IExportableState<QuestSaveData>, data.Quests, QuestsPart, skipped);
        Import(services.Variables as IExportableState<VariableSaveData>, data.Variables, VariablesPart, skipped);
        Import(services.Visits as IExportableState<VisitSaveData>, data.Visits, VisitsPart, skipped);
        return new DialogRestoreResult(data.Sessions.ToList(), skipped);
    }

    private static IExportableState<StandingSaveData>? StandingStore(DialogServices services) =>
        services.Standing as IExportableState<StandingSaveData>
        ?? (services.Standing as StandingService)?.Store as IExportableState<StandingSaveData>;

    private static T? Export<T>(IExportableState<T>? source, string part, List<string> skipped) where T : class
    {
        if (source is null) { skipped.Add(part); return null; }
        return source.ExportState();
    }

    private static void Import<T>(IExportableState<T>? target, T? data, string part, List<string> skipped) where T : class
    {
        if (data is null) return;
        if (target is null) { skipped.Add(part); return; }
        target.ImportState(data);
    }
}
