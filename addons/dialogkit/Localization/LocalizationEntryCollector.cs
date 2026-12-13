using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Localization;

/// <summary>
/// Enumerates every keyed text in graphs, characters and factions. Entries without a key are skipped.
/// A key used twice with the same source text is merged into one entry; with different text it is also
/// reported as a conflict (its first occurrence still appears in <see cref="LocalizationCollection.Entries"/>).
/// </summary>
public static class LocalizationEntryCollector
{
    /// <summary>Collects entries from the given content. Null collections count as empty.</summary>
    public static LocalizationCollection Collect(
        IEnumerable<DialogGraph> graphs,
        IEnumerable<CharacterDef>? characters = null,
        IEnumerable<FactionDef>? factions = null)
    {
        var all = graphs.SelectMany(GraphEntries)
            .Concat((characters ?? Array.Empty<CharacterDef>()).Select(c => Keyed(c.Name, $"character {c.Id}")))
            .Concat((factions ?? Array.Empty<FactionDef>()).Select(f => Keyed(f.Name, $"faction {f.Id}")))
            .OfType<LocalizationEntry>()
            .ToList();

        var entries = new List<LocalizationEntry>();
        var conflicts = new List<LocalizationConflict>();
        foreach (var group in all.GroupBy(e => e.Key, StringComparer.Ordinal))
        {
            var first = group.First();
            entries.Add(first);
            if (group.Select(e => e.SourceText).Distinct(StringComparer.Ordinal).Skip(1).Any())
                conflicts.Add(new LocalizationConflict(group.Key, group.ToList()));
        }
        return new LocalizationCollection(entries, conflicts);
    }

    private static IEnumerable<LocalizationEntry?> GraphEntries(DialogGraph graph)
    {
        foreach (var node in graph.Nodes)
        {
            var nodeContext = $"graph {graph.Id}, node {node.Id}";
            switch (node)
            {
                case LineNode line:
                    yield return Keyed(line.Text, nodeContext);
                    break;
                case AiLineNode ai:
                    yield return Keyed(ai.Fallback, nodeContext);
                    break;
                case ChoiceNode choice:
                    yield return Keyed(choice.Prompt, $"{nodeContext}, prompt");
                    foreach (var option in choice.Options)
                    {
                        var optionContext = $"{nodeContext}, option {option.Id}";
                        yield return Keyed(option.Text, optionContext);
                        yield return Keyed(option.DisabledReason, $"{optionContext}, disabled reason");
                    }
                    break;
            }
        }
    }

    private static LocalizationEntry? Keyed(LocalizedText? text, string context) =>
        text is { Key.Length: > 0 } t ? new LocalizationEntry(t.Key, t.Fallback, context) : null;
}
