using System.Linq;
using DialogKit.Core;

namespace DialogKit.Localization;

/// <summary>
/// Gives authored texts a localization key derived from their location. Only texts with an empty key and a
/// non-empty fallback are changed; existing keys are kept. Every method returns a new record and leaves the input untouched.
/// </summary>
public static class LocalizationKeyAssigner
{
    /// <summary>Returns a copy of <paramref name="graph"/> whose line, choice, option and AI line texts have keys.</summary>
    public static DialogGraph Assign(DialogGraph graph) => graph with
    {
        Nodes = graph.Nodes.Select(node => AssignNode(graph.Id, node)).ToList(),
    };

    /// <summary>Returns a copy of <paramref name="character"/> whose name has a key.</summary>
    public static CharacterDef Assign(CharacterDef character) => character with
    {
        Name = WithKey(character.Name, LocalizationKeys.Character(character.Id)),
    };

    /// <summary>Returns a copy of <paramref name="faction"/> whose name has a key.</summary>
    public static FactionDef Assign(FactionDef faction) => faction with
    {
        Name = WithKey(faction.Name, LocalizationKeys.Faction(faction.Id)),
    };

    private static DialogNode AssignNode(string graphId, DialogNode node) => node switch
    {
        LineNode line => line with { Text = WithKey(line.Text, LocalizationKeys.Line(graphId, line.Id)) },
        ChoiceNode choice => choice with
        {
            Prompt = choice.Prompt is null ? null : WithKey(choice.Prompt, LocalizationKeys.Prompt(graphId, choice.Id)),
            Options = choice.Options.Select(o => AssignOption(graphId, choice.Id, o)).ToList(),
        },
        AiLineNode ai => ai with { Fallback = WithKey(ai.Fallback, LocalizationKeys.Line(graphId, ai.Id)) },
        _ => node,
    };

    private static DialogOption AssignOption(string graphId, string nodeId, DialogOption option) => option with
    {
        Text = WithKey(option.Text, LocalizationKeys.Option(graphId, nodeId, option.Id)),
        DisabledReason = option.DisabledReason is null
            ? null
            : WithKey(option.DisabledReason, LocalizationKeys.OptionDisabled(graphId, nodeId, option.Id)),
    };

    private static LocalizedText WithKey(LocalizedText text, string key) =>
        text.Key.Length == 0 && text.Fallback.Length > 0 ? text with { Key = key } : text;
}
