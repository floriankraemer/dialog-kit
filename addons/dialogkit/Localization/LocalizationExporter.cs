using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Localization;

/// <summary>Outcome of merging extracted entries into an existing table.</summary>
/// <param name="Table">The merged table.</param>
/// <param name="Added">Keys that were not in the existing table.</param>
/// <param name="Obsolete">Keys that are no longer in the source. They are kept in <paramref name="Table"/>, not deleted.</param>
public sealed record MergeResult(LocalizationTable Table, IReadOnlyList<string> Added, IReadOnlyList<string> Obsolete);

/// <summary>Merges source entries into a translation table without losing translator work.</summary>
public static class LocalizationExporter
{
    /// <summary>
    /// Every entry key ends up in the table. The source locale column is overwritten with the source text;
    /// other locales keep their existing text (or are empty). Keys no longer present are kept and listed as obsolete.
    /// Locales are ordered: source first, then <paramref name="locales"/>, then any remaining existing locales.
    /// </summary>
    public static MergeResult Merge(
        LocalizationTable existing,
        IEnumerable<LocalizationEntry> entries,
        string sourceLocale,
        IEnumerable<string> locales)
    {
        var distinctEntries = entries
            .GroupBy(e => e.Key, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        var entryKeys = distinctEntries.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        var existingKeys = existing.Keys;
        var existingKeySet = existingKeys.ToHashSet(StringComparer.Ordinal);

        var outLocales = new[] { sourceLocale }
            .Concat(locales)
            .Concat(existing.Locales)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var columns = outLocales.ToDictionary(l => l, _ => new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var locale in outLocales)
        {
            var column = columns[locale];
            foreach (var key in existingKeys.Concat(distinctEntries.Select(e => e.Key)))
            {
                var text = existing.Find(locale, key);
                column[key] = text ?? "";
            }
        }
        foreach (var entry in distinctEntries)
            columns[sourceLocale][entry.Key] = entry.SourceText;

        var texts = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (locale, column) in columns) texts[locale] = column;

        var added = distinctEntries.Select(e => e.Key).Where(k => !existingKeySet.Contains(k)).ToList();
        var obsolete = existingKeys.Where(k => !entryKeys.Contains(k)).ToList();
        return new MergeResult(new LocalizationTable(outLocales, texts), added, obsolete);
    }
}
