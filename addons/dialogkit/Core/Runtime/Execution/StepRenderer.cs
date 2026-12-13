using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>Builds the user-facing steps. Pure: no events, effects or transcript writes (so restore can reuse it).</summary>
internal static class StepRenderer
{
    public static string Translate(DialogContext ctx, LocalizedText text, IReadOnlyDictionary<string, object?>? args = null) =>
        ctx.Services.Localizer.Translate(text, ctx.Locale, args ?? DefaultTextArguments.Build(ctx));

    /// <summary>Node speaker, else the session character, else the graph character, else the narrator.</summary>
    public static string Speaker(string? nodeSpeaker, DialogContext ctx) =>
        nodeSpeaker ?? ctx.Character?.Id ?? ctx.Graph.CharacterId ?? Speakers.Narrator;

    public static LineStep Line(LineNode node, DialogContext ctx) =>
        new(node.Id, Speaker(node.Speaker, ctx), Translate(ctx, node.Text), false);

    public static LineStep AiLine(AiLineNode node, DialogContext ctx, string? generatedText) =>
        new(node.Id, Speaker(node.Speaker, ctx), generatedText ?? Translate(ctx, node.Fallback), generatedText is not null);

    /// <summary>Options in authored order; once-only options already chosen and hidden-failing ones are omitted.</summary>
    public static ChoiceStep Choice(ChoiceNode node, DialogContext ctx, IConditionEvaluator conditions)
    {
        var args = DefaultTextArguments.Build(ctx);
        var options = new List<PresentedOption>();
        foreach (var option in node.Options)
        {
            if (option.OnceOnly && ctx.Services.Visits.WasOptionChosen(ctx.PlayerId, ctx.Graph.Id, option.Id)) continue;
            var text = Translate(ctx, option.Text, args);
            if (conditions.Evaluate(option.Condition, ctx)) options.Add(new PresentedOption(option.Id, text, true, null));
            else if (option.Visibility == OptionVisibility.ShowDisabled)
                options.Add(new PresentedOption(option.Id, text, false, option.DisabledReason is null ? null : Translate(ctx, option.DisabledReason, args)));
        }
        var prompt = node.Prompt is { IsEmpty: false } p ? Translate(ctx, p, args) : null;
        return new ChoiceStep(node.Id, prompt, options);
    }
}
