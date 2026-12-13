#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DialogKit.Editor;

/// <summary>Small factory methods for the editor's form controls. Text controls commit on Enter and on losing focus, only when changed.</summary>
internal static class EditorUi
{
    public static readonly Color ErrorColor = new(1f, 0.45f, 0.4f);

    /// <summary>The editor scale (HiDPI / user setting); 1 outside the editor. Custom minimum sizes must be multiplied by it.</summary>
    public static float Scale => Engine.IsEditorHint() && EditorInterface.Singleton is { } ei ? ei.GetEditorScale() : 1f;

    /// <summary>A size in pixels at 100% editor scale, scaled to the current editor scale.</summary>
    public static float Px(float value) => value * Scale;

    /// <summary>A color of the editor theme (so light and dark themes both stay readable), or <paramref name="fallback"/> outside the editor.</summary>
    public static Color ThemeColor(string name, Color fallback)
    {
        if (!Engine.IsEditorHint() || EditorInterface.Singleton is not { } ei) return fallback;
        var theme = ei.GetEditorTheme();
        return theme.HasColor(name, "Editor") ? theme.GetColor(name, "Editor") : fallback;
    }

    public static Label Header(string text)
    {
        var l = new Label { Text = text };
        l.AddThemeColorOverride("font_color", ThemeColor("accent_color", new Color(0.7f, 0.85f, 1f)));
        return l;
    }

    public static Label ErrorLabel(string name)
    {
        var l = new Label { Name = name, Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(100, 0) };
        l.AddThemeColorOverride("font_color", ErrorColor);
        return l;
    }

    public static void SetError(Label label, string? message)
    {
        label.Text = message ?? "";
        label.Visible = !string.IsNullOrEmpty(message);
    }

    public static Label Note(string text, string name = "")
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(100, 0) };
        if (name.Length > 0) l.Name = name;
        l.AddThemeColorOverride("font_color", ThemeColor("font_disabled_color", new Color(0.7f, 0.7f, 0.7f)));
        return l;
    }

    public static Button Btn(string name, string text, Action onPress)
    {
        var b = new Button { Name = name, Text = text };
        b.Pressed += onPress;
        return b;
    }

    public static LineEdit Line(string name, string text, Action<string> commit, string placeholder = "")
    {
        var e = new LineEdit { Name = name, Text = text, PlaceholderText = placeholder, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var last = text;
        void Commit()
        {
            if (e.Text == last) return;
            last = e.Text;
            commit(e.Text);
        }
        e.TextSubmitted += _ => Commit();
        e.FocusExited += Commit;
        return e;
    }

    public static TextEdit Multi(string name, string text, Action<string> commit, float minHeight = 64)
    {
        var e = new TextEdit
        {
            Name = name,
            Text = text,
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(Px(100), Px(minHeight)),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        var last = text;
        e.FocusExited += () =>
        {
            if (e.Text == last) return;
            last = e.Text;
            commit(e.Text);
        };
        return e;
    }

    public static CheckBox Check(string name, string text, bool value, Action<bool> commit)
    {
        var c = new CheckBox { Name = name, Text = text, ButtonPressed = value };
        c.Toggled += on => commit(on);
        return c;
    }

    /// <summary>A dropdown of ids. Item 0 is "(none)" when <paramref name="allowNone"/>; a current id that is not in the list is kept and marked.</summary>
    public static OptionButton Picker(string name, IEnumerable<string> ids, string? current, Action<string?> onPick, bool allowNone = true, string noneText = "(none)")
    {
        var b = new OptionButton { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Flat = false, FitToLongestItem = false, ClipText = true };
        var items = ids.Distinct().ToList();
        if (allowNone)
        {
            b.AddItem(noneText);
            b.SetItemMetadata(0, "");
        }
        foreach (var id in items)
        {
            b.AddItem(id);
            b.SetItemMetadata(b.ItemCount - 1, id);
        }
        if (!string.IsNullOrEmpty(current) && !items.Contains(current))
        {
            b.AddItem(current + " (missing)");
            b.SetItemMetadata(b.ItemCount - 1, current);
        }
        var selected = 0;
        for (var i = 0; i < b.ItemCount; i++)
            if (b.GetItemMetadata(i).AsString() == (current ?? "")) selected = i;
        if (b.ItemCount > 0) b.Select(selected);
        b.ItemSelected += idx =>
        {
            var id = b.GetItemMetadata((int)idx).AsString();
            onPick(id.Length == 0 ? null : id);
        };
        return b;
    }

    /// <summary>Selects the item whose id is <paramref name="id"/> and raises the selection callback (used by tests and shortcuts).</summary>
    public static void Choose(OptionButton picker, string? id)
    {
        for (var i = 0; i < picker.ItemCount; i++)
            if (picker.GetItemMetadata(i).AsString() == (id ?? ""))
            {
                picker.Select(i);
                picker.EmitSignal(OptionButton.SignalName.ItemSelected, i);
                return;
            }
    }

    public static HBoxContainer Row(string label, Control content, float labelWidth = 90)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = label, CustomMinimumSize = new Vector2(Px(labelWidth), 0), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin });
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(content);
        return row;
    }

    public static void ClearChildren(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }

    public static string Indented(System.Text.Json.Nodes.JsonNode node) =>
        node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
#endif
