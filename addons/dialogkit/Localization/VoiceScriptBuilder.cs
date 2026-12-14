using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DialogKit.Core;

namespace DialogKit.Localization;

/// <summary>Builds the recording script for one locale as CSV: <c>key,speaker,graph,node,option,text,voice_path</c>.</summary>
public static class VoiceScriptBuilder
{
    public const string Header = "key,speaker,graph,node,option,text,voice_path";

    /// <param name="texts">See <see cref="VoicedTextCollector"/>.</param>
    /// <param name="locale">Target locale.</param>
    /// <param name="localizer">Translates the text; null uses the authored fallback text.</param>
    /// <param name="exists">File probe; null = nothing exists, so every voice_path is the expected location.</param>
    /// <returns>CSV with a header row and a trailing newline. voice_path is the existing file, else where the recording belongs.</returns>
    public static string Build(
        IEnumerable<VoicedText> texts, string locale, ILocalizer? localizer = null, Func<string, bool>? exists = null,
        string pattern = ConventionVoiceResolver.DefaultPattern, IReadOnlyList<string>? extensions = null)
    {
        var resolver = new ConventionVoiceResolver(exists ?? (_ => false), pattern, null, extensions);
        var sb = new StringBuilder(Header).Append('\n');
        foreach (var t in texts)
        {
            var text = localizer is null ? t.Text : localizer.Translate(new LocalizedText(t.Key, t.Text), locale);
            var path = resolver.Resolve(t.ToRequest(locale)) ?? VoiceCoverage.ExpectedPath(t, locale, pattern, extensions);
            sb.Append(CsvCodec.FormatRow(new[] { t.Key, t.SpeakerId, t.GraphId, t.NodeId, t.OptionId ?? "", text, path })).Append('\n');
        }
        return sb.ToString();
    }
}
