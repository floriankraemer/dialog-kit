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

/// <summary>Edits a list of effects: rows with remove buttons, a JSON box for the whole list and a form that adds one effect from a registered handler.</summary>
[Tool]
internal sealed partial class EffectsField : VBoxContainer
{
    private readonly EditorServices _svc;
    private readonly string _name;
    private readonly Action<IReadOnlyList<EffectDef>> _commit;
    private readonly VBoxContainer _rows = new();
    private readonly TextEdit _json;
    private readonly Label _error;
    private ParamForm? _form;
    private IReadOnlyList<EffectDef> _value;

    public EffectsField(EditorServices svc, string name, string label, IReadOnlyList<EffectDef> value, Action<IReadOnlyList<EffectDef>> commit)
    {
        _svc = svc;
        _name = name;
        _commit = commit;
        _value = value;
        Name = name + "_field";
        AddChild(new Label { Text = label });
        _rows.Name = name + "_rows";
        AddChild(_rows);
        _json = EditorUi.Multi(name + "_json", Json(value), OnJson, 110);
        AddChild(_json);
        _error = EditorUi.ErrorLabel(name + "_error");
        AddChild(_error);
        AddChild(BuildAdd());
        ShowRows();
    }

    private static string Json(IReadOnlyList<EffectDef> v) => EditorUi.Indented(DialogJsonFragments.WriteEffects(v));

    private void Apply(IReadOnlyList<EffectDef> value)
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
            row.AddChild(new Label { Text = EffectFormatter.Format(_value[i]), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true });
            row.AddChild(EditorUi.Btn($"{_name}_remove_{i}", "x", () => Apply(_value.Where((_, j) => j != index).ToList())));
            _rows.AddChild(row);
        }
    }

    private void OnJson(string text)
    {
        try
        {
            var node = string.IsNullOrWhiteSpace(text) ? new JsonArray() : JsonNode.Parse(text);
            _value = DialogJsonFragments.ReadEffects(node);
            EditorUi.SetError(_error, null);
            ShowRows();
            _commit(_value);
        }
        catch (Exception e) when (e is JsonException or DialogException)
        {
            EditorUi.SetError(_error, e.Message);
        }
    }

    private Control BuildAdd()
    {
        var box = new VBoxContainer { Name = _name + "_add" };
        var types = _svc.Registry.Effects.Select(c => c.Type).OrderBy(t => t, StringComparer.Ordinal).ToList();
        var host = new VBoxContainer();
        var type = types.FirstOrDefault();
        void Show(string? t)
        {
            EditorUi.ClearChildren(host);
            _form = null;
            var handler = t is null ? null : _svc.Registry.GetEffect(t);
            if (handler is null) return;
            host.AddChild(EditorUi.Note(handler.Description));
            _form = new ParamForm(_svc, handler.Schema, null);
            host.AddChild(_form);
        }
        box.AddChild(EditorUi.Row("add effect", EditorUi.Picker(_name + "_type", types, type, t =>
        {
            type = t;
            Show(t);
        }, allowNone: false)));
        box.AddChild(host);
        box.AddChild(EditorUi.Btn(_name + "_add_button", "Add effect", () =>
        {
            if (type is null || _form is null) return;
            try
            {
                Apply(_value.Append(new EffectDef(type, _form.Collect())).ToList());
            }
            catch (DialogException e)
            {
                EditorUi.SetError(_error, e.Message);
            }
        }));
        Show(type);
        return box;
    }
}
#endif
