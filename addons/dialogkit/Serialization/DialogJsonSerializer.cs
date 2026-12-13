using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>
/// JSON implementation of <see cref="IDialogSerializer"/>. Output is indented with stable key order so files diff well in
/// version control. See docs/data-format.md for the format.
/// </summary>
public sealed class DialogJsonSerializer : IDialogSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Write(DialogGraph graph) => Render(ContentJsonWriter.Graph(graph));
    public string Write(CharacterDef character) => Render(ContentJsonWriter.Character(character));
    public string Write(FactionDef faction) => Render(ContentJsonWriter.Faction(faction));

    public DialogGraph ReadGraph(string text) => ContentJsonReader.Graph(text);
    public CharacterDef ReadCharacter(string text) => ContentJsonReader.Character(text);
    public FactionDef ReadFaction(string text) => ContentJsonReader.Faction(text);

    private static string Render(JsonNode node) => node.ToJsonString(Options);
}
