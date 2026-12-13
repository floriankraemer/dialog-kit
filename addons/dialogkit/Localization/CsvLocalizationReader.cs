using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Localization;

/// <summary>Reads Godot's translation CSV: header <c>keys,&lt;locale&gt;,...</c>, then one row per key.</summary>
public static class CsvLocalizationReader
{
    /// <summary>Parses CSV text into a table. Missing trailing cells read as empty; a later duplicate key wins.</summary>
    public static LocalizationTable Read(string csv)
    {
        var rows = CsvCodec.Parse(csv);
        if (rows.Count == 0)
            return new LocalizationTable(new List<string>(), new Dictionary<string, IReadOnlyDictionary<string, string>>());

        var locales = rows[0].Skip(1).ToList();
        var columns = locales.ToDictionary(l => l, _ => new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var row in rows.Skip(1))
        {
            var key = row[0];
            for (var i = 0; i < locales.Count; i++)
                columns[locales[i]][key] = i + 1 < row.Count ? row[i + 1] : "";
        }

        var texts = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (locale, column) in columns) texts[locale] = column;
        return new LocalizationTable(locales, texts);
    }
}
