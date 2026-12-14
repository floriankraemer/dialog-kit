using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Localization;

/// <summary>A voiced text and the locales in which no audio file resolves for it.</summary>
public sealed record MissingVoice(VoicedText Text, IReadOnlyList<string> Locales);

/// <summary>Finds voiced texts that lack an audio file, using <see cref="ConventionVoiceResolver"/> (so the same lookup as at runtime).</summary>
public static class VoiceCoverage
{
    /// <param name="texts">See <see cref="VoicedTextCollector"/>.</param>
    /// <param name="locales">Locales to check, each looked up with its language part and <paramref name="fallbackLocale"/>.</param>
    /// <param name="exists">File probe.</param>
    /// <returns>Only texts that miss at least one locale, in input order.</returns>
    public static IReadOnlyList<MissingVoice> Find(
        IEnumerable<VoicedText> texts, IEnumerable<string> locales, Func<string, bool> exists,
        string pattern = ConventionVoiceResolver.DefaultPattern, string? fallbackLocale = null, IReadOnlyList<string>? extensions = null)
    {
        var localeList = locales.Distinct(StringComparer.Ordinal).ToList();
        var resolver = new ConventionVoiceResolver(exists, pattern, fallbackLocale, extensions);
        var result = new List<MissingVoice>();
        foreach (var text in texts)
        {
            var missing = localeList.Where(l => resolver.Resolve(text.ToRequest(l)) is null).ToList();
            if (missing.Count > 0) result.Add(new MissingVoice(text, missing));
        }
        return result;
    }

    /// <summary>The first path the resolver would probe for <paramref name="text"/> (where a recording should be placed); empty when none.</summary>
    public static string ExpectedPath(VoicedText text, string locale, string pattern = ConventionVoiceResolver.DefaultPattern, IReadOnlyList<string>? extensions = null)
    {
        string? first = null;
        new ConventionVoiceResolver(p => { first ??= p; return false; }, pattern, null, extensions).Resolve(text.ToRequest(locale));
        return first ?? "";
    }
}
