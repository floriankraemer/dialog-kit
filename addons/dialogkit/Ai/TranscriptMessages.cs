using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>Maps a dialog transcript onto alternating chat messages.</summary>
internal static class TranscriptMessages
{
    private const string Opening = "(The conversation begins.)";

    /// <summary>
    /// Character lines become assistant turns, everything else user turns (other speakers are tagged).
    /// Consecutive same-role turns are merged and the conversation always starts with a user turn.
    /// <paramref name="finalUserText"/> is appended as the last user turn.
    /// </summary>
    public static List<AiMessage> Build(DialogContext ctx, string finalUserText)
    {
        var list = new List<AiMessage>();
        void Add(AiRole role, string text)
        {
            if (list.Count > 0 && list[^1].Role == role)
                list[^1] = list[^1] with { Content = list[^1].Content + "\n" + text };
            else
                list.Add(new AiMessage(role, text));
        }

        foreach (var e in ctx.Transcript)
        {
            if (string.IsNullOrWhiteSpace(e.Text)) continue;
            var text = e.Text.Trim();
            if (ctx.Character != null && e.SpeakerId == ctx.Character.Id) Add(AiRole.Assistant, text);
            else if (e.SpeakerId == Speakers.Player) Add(AiRole.User, text);
            else Add(AiRole.User, $"[{e.SpeakerId}] {text}");
        }
        Add(AiRole.User, finalUserText);
        if (list[0].Role == AiRole.Assistant) list.Insert(0, new AiMessage(AiRole.User, Opening));
        return list;
    }
}
