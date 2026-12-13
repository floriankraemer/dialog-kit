#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.Editor;

/// <summary>Edits a list of events: rows with remove buttons, a JSON box and a name + payload form to add one.</summary>
[Tool]
internal sealed partial class EventsField : VBoxContainer
{
    private readonly string _name;
    private readonly Action<IReadOnlyList<EventDef>> _commit;
    private readonly VBoxContainer _rows = new();
    private readonly TextEdit _json;
    private readonly Label _error;
    private IReadOnlyList<EventDef> _value;

    public EventsField(string name, string label, IReadOnlyList<EventDef> value, Action<IReadOnlyList<EventDef>> commit)
    {
        _name = name;
        _commit = commit;
        _value = value;
        Name = name + "_field";
        AddChild(new Label { Text = label });
        _rows.Name = name + "_rows";
        AddChild(_rows);
        _json = EditorUi.Multi(name + "_json", Json(value), OnJson, 48);
        AddChild(_json);
        _error = EditorUi.ErrorLabel(name + "_error");
        AddChild(_error);

        var nameEdit = new LineEdit { Name = name + "_new_name", PlaceholderText = "event name", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var payload = new LineEdit { Name = name + "_new_payload", PlaceholderText = "payload JSON (optional)", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var add = new VBoxContainer();
        add.AddChild(nameEdit);
        add.AddChild(payload);
        add.AddChild(EditorUi.Btn(name + "_add_button", "Add event", () =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(nameEdit.Text)) throw new DialogException("An event needs a name.");
                var bag = string.IsNullOrWhiteSpace(payload.Text) ? ParamBag.Empty : ParamBagJson.FromJson(JsonNode.Parse(payload.Text), "payload");
                Apply(_value.Append(new EventDef(nameEdit.Text.Trim(), bag)).ToList());
                nameEdit.Text = "";
                payload.Text = "";
            }
            catch (Exception e) when (e is JsonException or DialogException)
            {
                EditorUi.SetError(_error, e.Message);
            }
        }));
        AddChild(add);
        ShowRows();
    }

    private static string Json(IReadOnlyList<EventDef> v) => EditorUi.Indented(DialogJsonFragments.WriteEvents(v));

    private void Apply(IReadOnlyList<EventDef> value)
    {
        EditorUi.SetError(_error, null);
        _value = value;
        _json.Text = Json(value);
        ShowRows();
        _commit(value);
    }

    private void ShowRows()
    {
        EditorUi.ClearChildren(_rows);
        for (var i = 0; i < _value.Count; i++)
        {
            var index = i;
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = _value[i].Name + (_value[i].Payload.Count > 0 ? " " + _value[i].Payload : ""), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true });
            row.AddChild(EditorUi.Btn($"{_name}_remove_{i}", "x", () => Apply(_value.Where((_, j) => j != index).ToList())));
            _rows.AddChild(row);
        }
    }

    private void OnJson(string text)
    {
        try
        {
            var node = string.IsNullOrWhiteSpace(text) ? new JsonArray() : JsonNode.Parse(text);
            _value = DialogJsonFragments.ReadEvents(node);
            EditorUi.SetError(_error, null);
            ShowRows();
            _commit(_value);
        }
        catch (Exception e) when (e is JsonException or DialogException)
        {
            EditorUi.SetError(_error, e.Message);
        }
    }
}
#endif
