using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Converts content to and from its text representation.</summary>
public interface IDialogSerializer
{
    string Write(DialogGraph graph);
    string Write(CharacterDef character);
    string Write(FactionDef faction);

    /// <exception cref="DialogFormatException">The text is not valid content.</exception>
    DialogGraph ReadGraph(string text);
    /// <exception cref="DialogFormatException">The text is not valid content.</exception>
    CharacterDef ReadCharacter(string text);
    /// <exception cref="DialogFormatException">The text is not valid content.</exception>
    FactionDef ReadFaction(string text);
}
