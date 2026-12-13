using System.Collections.Generic;

namespace DialogKit.Localization;

/// <summary>One translatable source string: its key, the source-language text and where it is used.</summary>
public sealed record LocalizationEntry(string Key, string SourceText, string Context);

/// <summary>A key that occurs with different source texts. <see cref="Occurrences"/> lists every use.</summary>
public sealed record LocalizationConflict(string Key, IReadOnlyList<LocalizationEntry> Occurrences);

/// <summary>Result of collecting entries: one entry per key, plus the keys that were defined inconsistently.</summary>
public sealed record LocalizationCollection(IReadOnlyList<LocalizationEntry> Entries, IReadOnlyList<LocalizationConflict> Conflicts);
