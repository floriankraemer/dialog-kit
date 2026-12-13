using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Localization;

/// <summary>
/// Translations as a table: locale column → (key → text). <see cref="Locales"/> keeps column order.
/// An empty text counts as untranslated.
/// </summary>
public sealed class LocalizationTable
{
    /// <summary>Creates a table. <paramref name="texts"/> maps each locale in <paramref name="locales"/> to its key/text column.</summary>
    public LocalizationTable(
        IReadOnlyList<string> locales,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> texts)
    {
        Locales = locales;
        Texts = texts;
    }

    /// <summary>Locale codes in column order.</summary>
    public IReadOnlyList<string> Locales { get; }

    /// <summary>Locale → key → text.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Texts { get; }

    /// <summary>All keys in any locale, sorted ordinally.</summary>
    public IReadOnlyList<string> Keys =>
        Texts.Values.SelectMany(column => column.Keys).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>The stored text for <paramref name="key"/> in <paramref name="locale"/>, or null when there is no such cell.</summary>
    public string? Find(string locale, string key) =>
        Texts.TryGetValue(locale, out var column) && column.TryGetValue(key, out var text) ? text : null;
}
