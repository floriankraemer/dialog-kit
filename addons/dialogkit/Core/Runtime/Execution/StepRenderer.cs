using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>Builds the user-facing steps. Pure: no events, effects or transcript writes (so restore and refresh can reuse it).</summary>
internal static class StepRenderer
{
    public static string Translate(DialogContext ctx, LocalizedText text, IReadOnlyDictionary<string, object?>? args = null) =>
        ctx.Services.Localizer.Translate(text, ctx.Locale, args ?? DefaultTextArguments.Build(ctx));

    /// <summary>Node speaker, else the session character, else the graph character, else the narrator.</summary>
    public static string Speaker(string? nodeSpeaker, DialogContext ctx) =>
        nodeSpeaker ?? ctx.Character?.Id ?? ctx.Graph.CharacterId ?? Speakers.Narrator;

    /// <summary>Resolved audio file of a text, or null (no resolver, empty text, no file).</summary>
    public static string? Voice(DialogContext ctx, LocalizedText? text, string? explicitPath, string speaker, string nodeId, string? optionId = null)
    {
        if (ctx.Services.Voice is not { } resolver || text is null) return null;
        if (text.Key.Length == 0 && explicitPath is null) return null;
        return resolver.Resolve(new VoiceRequest(text.Key, ctx.Locale, speaker, ctx.Graph.Id, nodeId, optionId, explicitPath));
    }

    public static LineStep Line(LineNode node, DialogContext ctx)
    {
        var speaker = Speaker(node.Speaker, ctx);
        return new(node.Id, speaker, Translate(ctx, node.Text), false, Voice(ctx, node.Text, node.Voice, speaker, node.Id));
    }

    public static LineStep AiLine(AiLineNode node, DialogContext ctx, string? generatedText)
    {
        var speaker = Speaker(node.Speaker, ctx);
        return generatedText is null
            ? new(node.Id, speaker, Translate(ctx, node.Fallback), false, Voice(ctx, node.Fallback, node.Voice, speaker, node.Id))
            : new(node.Id, speaker, generatedText, true);
    }

    /// <summary>Options in authored order; once-only options already chosen and hidden-failing ones are omitted.</summary>
    public static ChoiceStep Choice(ChoiceNode node, DialogContext ctx, IConditionEvaluator conditions)
    {
        var args = DefaultTextArguments.Build(ctx);
        var options = new List<PresentedOption>();
        foreach (var option in node.Options)
        {
            if (option.OnceOnly && ctx.Services.Visits.WasOptionChosen(ctx.PlayerId, ctx.Graph.Id, option.Id)) continue;
            var text = Translate(ctx, option.Text, args);
            var voice = Voice(ctx, option.Text, option.Voice, Speakers.Player, node.Id, option.Id);
            if (conditions.Evaluate(option.Condition, ctx)) options.Add(new PresentedOption(option.Id, text, true, null, voice));
            else if (option.Visibility == OptionVisibility.ShowDisabled)
                options.Add(new PresentedOption(option.Id, text, false, option.DisabledReason is null ? null : Translate(ctx, option.DisabledReason, args), voice));
        }
        var prompt = node.Prompt is { IsEmpty: false } p ? Translate(ctx, p, args) : null;
        var promptVoice = prompt is null ? null : Voice(ctx, node.Prompt, node.PromptVoice, Speaker(null, ctx), node.Id);
        return new ChoiceStep(node.Id, prompt, options, promptVoice);
    }
}
