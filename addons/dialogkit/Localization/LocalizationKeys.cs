namespace DialogKit.Localization;

/// <summary>
/// The localization key scheme. Ids are used as-is, so keys stay stable as long as graph, node,
/// option, character and faction ids do not change.
/// </summary>
public static class LocalizationKeys
{
    /// <summary>Key of a line's text, or of an AI line's fallback text.</summary>
    public static string Line(string graphId, string nodeId) => $"dlg.{graphId}.{nodeId}";

    /// <summary>Key of a choice node's prompt.</summary>
    public static string Prompt(string graphId, string nodeId) => $"dlg.{graphId}.{nodeId}.prompt";

    /// <summary>Key of a choice option's text.</summary>
    public static string Option(string graphId, string nodeId, string optionId) => $"dlg.{graphId}.{nodeId}.{optionId}";

    /// <summary>Key of the reason shown for a disabled choice option.</summary>
    public static string OptionDisabled(string graphId, string nodeId, string optionId) =>
        $"dlg.{graphId}.{nodeId}.{optionId}.disabled";

    /// <summary>Key of a character's display name.</summary>
    public static string Character(string characterId) => $"chr.{characterId}.name";

    /// <summary>Key of a faction's display name.</summary>
    public static string Faction(string factionId) => $"fac.{factionId}.name";
}
