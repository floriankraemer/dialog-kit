using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Localization;

/// <summary>
/// One text that can be spoken: a line, the fallback of an ai_line, a choice prompt or an option.
/// <see cref="OptionId"/> is set for options only; <see cref="Voice"/> is the explicit audio path override.
/// </summary>
public sealed record VoicedText(string Key, string SpeakerId, string GraphId, string NodeId, string? OptionId, string Text, string? Voice)
{
    /// <summary>The request a resolver gets for this text in <paramref name="locale"/>.</summary>
    public VoiceRequest ToRequest(string locale) => new(Key, locale, SpeakerId, GraphId, NodeId, OptionId, Voice);
}

/// <summary>Lists the voiced texts of graphs, with the same speaker rules as the runtime (options are spoken by the player).</summary>
public static class VoicedTextCollector
{
    /// <summary>Texts of <paramref name="graphs"/> in authored order. Empty texts without an explicit voice path are skipped.</summary>
    public static IReadOnlyList<VoicedText> Collect(IEnumerable<DialogGraph> graphs)
    {
        var result = new List<VoicedText>();
        foreach (var g in graphs)
        {
            var graphSpeaker = g.CharacterId ?? Speakers.Narrator;
            foreach (var node in g.Nodes)
            {
                switch (node)
                {
                    case LineNode l:
                        Add(result, l.Text, l.Voice, l.Speaker ?? graphSpeaker, g.Id, l.Id, null);
                        break;
                    case AiLineNode ai:
                        Add(result, ai.Fallback, ai.Voice, ai.Speaker ?? graphSpeaker, g.Id, ai.Id, null);
                        break;
                    case ChoiceNode c:
                        if (c.Prompt is not null) Add(result, c.Prompt, c.PromptVoice, graphSpeaker, g.Id, c.Id, null);
                        foreach (var o in c.Options) Add(result, o.Text, o.Voice, Speakers.Player, g.Id, c.Id, o.Id);
                        break;
                }
            }
        }
        return result;
    }

    private static void Add(List<VoicedText> list, LocalizedText text, string? voice, string speaker, string graph, string node, string? option)
    {
        if (text.IsEmpty && voice is null) return;
        list.Add(new VoicedText(text.Key, speaker, graph, node, option, text.Fallback, voice));
    }
}
