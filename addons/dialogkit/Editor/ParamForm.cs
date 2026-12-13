#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using Godot;

namespace DialogKit.Editor;

/// <summary>A form generated from a <see cref="ParamSchema"/> (reference parameters get pickers). <see cref="Collect"/> parses it back.</summary>
[Tool]
internal sealed partial class ParamForm : VBoxContainer
{
    private readonly List<(FieldDescriptor Field, Func<string> Read)> _fields = new();
    private readonly ParamBag _extras;

    /// <param name="onCommit">Called after a field was edited; null when a button collects the values.</param>
    public ParamForm(EditorServices services, ParamSchema schema, ParamBag? initial, Action? onCommit = null)
    {
        var bag = initial ?? ParamBag.Empty;
        var known = schema.Params.Select(p => p.Name).ToHashSet();
        _extras = new ParamBag(bag.Where(kv => !known.Contains(kv.Key)));
        foreach (var field in ParamFormBuilder.Fields(schema))
        {
            var text = bag.TryGetValue(field.Name, out var v) ? ParamFormBuilder.Format(field, v) : ParamFormBuilder.Format(field, field.Default);
            var (control, read) = Build(services, field, text, onCommit);
            control.TooltipText = field.Description;
            _fields.Add((field, read));
            AddChild(EditorUi.Row(field.Name + (field.Required ? "*" : ""), control, 110));
        }
        if (_fields.Count == 0) AddChild(EditorUi.Note("(no parameters)"));
    }

    /// <summary>Parses all fields; keys the schema does not know are kept.</summary>
    /// <exception cref="DialogException">A field is empty or malformed.</exception>
    public ParamBag Collect()
    {
        var values = _extras.ToDictionary(kv => kv.Key, kv => kv.Value);
        foreach (var (field, read) in _fields)
        {
            var parsed = ParamFormBuilder.Parse(field, read());
            if (parsed is null) values.Remove(field.Name);
            else values[field.Name] = parsed;
        }
        return new ParamBag(values);
    }

    private static (Control, Func<string>) Build(EditorServices svc, FieldDescriptor field, string text, Action? onCommit)
    {
        var name = "field_" + field.Name;
        void Done(string _ = "") => onCommit?.Invoke();
        switch (field.Type)
        {
            case ParamType.Bool:
                var check = EditorUi.Check(name, "", text == "true", on => Done());
                return (check, () => check.ButtonPressed ? "true" : "false");
            case ParamType.Enum when field.Choices.Count > 0:
                var en = EditorUi.Picker(name, field.Choices, text.Length == 0 ? null : text, p => Done(), allowNone: !field.Required);
                return (en, () => en.GetItemMetadata(en.Selected).AsString());
            case ParamType.CharacterRef or ParamType.FactionRef or ParamType.DialogRef or ParamType.NodeRef or ParamType.TierRef
                when svc.Options(field.Type).Count > 0:
                var pick = EditorUi.Picker(name, svc.Options(field.Type), text.Length == 0 ? null : text, p => Done(), allowNone: !field.Required);
                return (pick, () => pick.Selected < 0 ? "" : pick.GetItemMetadata(pick.Selected).AsString());
            default:
                var edit = EditorUi.Line(name, text, Done);
                return (edit, () => edit.Text);
        }
    }
}
#endif
