using System;
using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Localization;

/// <summary>Finds (locale, key) pairs that have no translation yet.</summary>
public static class MissingTranslations
{
    /// <summary>For each locale, the keys of <paramref name="entries"/> that <paramref name="localizer"/> cannot translate. Each key is reported once per locale.</summary>
    public static IReadOnlyList<(string Locale, string Key)> Find(
        IEnumerable<LocalizationEntry> entries,
        ILocalizer localizer,
        IEnumerable<string> locales)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
            if (seen.Add(entry.Key)) keys.Add(entry.Key);

        var missing = new List<(string Locale, string Key)>();
        foreach (var locale in locales)
            foreach (var key in keys)
                if (!localizer.HasKey(key, locale)) missing.Add((locale, key));
        return missing;
    }
}
