#if TOOLS
using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.Editor;

/// <summary>The "Graph" tab: graph character, entry node and dialog-scoped variables (JSON).</summary>
[Tool]
public partial class GraphSettingsView : FormBase
{
    private GraphEditor? _editor;
    private EditorServices? _svc;

    public GraphSettingsView()
    {
        Name = "Graph";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    internal void Bind(GraphEditor? editor, EditorServices services)
    {
        _editor = editor;
        _svc = services;
        Rebuild();
    }

    protected override void Build()
    {
        if (_editor is null || _svc is null)
        {
            AddChild(EditorUi.Note("Open a dialog to edit its settings."));
            return;
        }
        var g = _editor.Graph;
        AddChild(EditorUi.Header("Graph '" + g.Id + "'"));
        AddChild(EditorUi.Row("character", EditorUi.Picker("graph_character", _svc.CharacterIds, g.CharacterId, c => Run(() => _editor.SetCharacter(c)))));
        var nodes = _svc.NodeIds;
        AddChild(EditorUi.Row("entry node", EditorUi.Picker("graph_entry", nodes, g.EntryNodeId.Length == 0 ? null : g.EntryNodeId,
            n => Run(() =>
            {
                if (n is not null) _editor.SetEntry(n);
            }), allowNone: false)));
        AddChild(new Label { Text = "local variables (JSON object)" });
        AddChild(EditorUi.Multi("graph_variables", EditorUi.Indented(ParamBagJson.ToJson(g.LocalVariables)), text => Run(() =>
        {
            try
            {
                var node = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text);
                _editor.SetLocalVariables(ParamBagJson.FromJson(node, "variables"));
            }
            catch (JsonException e)
            {
                throw new DialogException("Not valid JSON: " + e.Message);
            }
        }), 100));
    }
}
#endif
