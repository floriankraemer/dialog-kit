#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.Editor;

/// <summary>Left panel: lists dialogs, characters and factions of the content root, with New, Rename and Delete.</summary>
[Tool]
public partial class ContentBrowser : VBoxContainer
{
    private readonly TabContainer _tabs = new() { Name = "kinds", SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Dictionary<ContentKind, ItemList> _lists = new();
    private readonly LineEdit _root = new() { Name = "content_root", SizeFlagsHorizontal = SizeFlags.ExpandFill };

    public ContentBrowser()
    {
        Name = "Content";
        CustomMinimumSize = new Vector2(EditorUi.Px(340), 0);
        var rootRow = new HBoxContainer();
        rootRow.AddChild(_root);
        rootRow.AddChild(EditorUi.Btn("set_root", "Set", () => RootChanged?.Invoke(_root.Text.Trim())));
        AddChild(new Label { Text = "Content folder" });
        AddChild(rootRow);
        AddChild(_tabs);
        foreach (var (kind, title) in new[] { (ContentKind.Graph, "Dialogs"), (ContentKind.Character, "Characters"), (ContentKind.Faction, "Factions") })
        {
            var list = new ItemList { Name = title, SizeFlagsVertical = SizeFlags.ExpandFill };
            var k = kind;
            list.ItemSelected += i => Opened?.Invoke(k, list.GetItemText((int)i));
            _lists[kind] = list;
            _tabs.AddChild(list);
        }
        var buttons = new HBoxContainer();
        buttons.AddChild(EditorUi.Btn("new_item", "New", () => NewRequested?.Invoke(ActiveKind)));
        buttons.AddChild(EditorUi.Btn("rename_item", "Rename", () =>
        {
            if (SelectedId is { } id) RenameRequested?.Invoke(ActiveKind, id);
        }));
        buttons.AddChild(EditorUi.Btn("delete_item", "Delete", () =>
        {
            if (SelectedId is { } id) DeleteRequested?.Invoke(ActiveKind, id);
        }));
        AddChild(buttons);
    }

    /// <summary>An item was selected.</summary>
    public event Action<ContentKind, string>? Opened;

    public event Action<ContentKind>? NewRequested;

    public event Action<ContentKind, string>? RenameRequested;

    public event Action<ContentKind, string>? DeleteRequested;

    /// <summary>The user asked to use another content folder.</summary>
    public event Action<string>? RootChanged;

    /// <summary>The kind of the visible tab.</summary>
    public ContentKind ActiveKind => _lists.ElementAt(Math.Max(0, _tabs.CurrentTab)).Key;

    /// <summary>The selected item of the visible tab.</summary>
    public string? SelectedId
    {
        get
        {
            var list = _lists[ActiveKind];
            var sel = list.GetSelectedItems();
            return sel.Length == 0 ? null : list.GetItemText(sel[0]);
        }
    }

    /// <summary>Shows the content folder text.</summary>
    public void SetRoot(string root) => _root.Text = root;

    /// <summary>Ids listed for a kind.</summary>
    public IReadOnlyList<string> ItemsOf(ContentKind kind) =>
        Enumerable.Range(0, _lists[kind].ItemCount).Select(i => _lists[kind].GetItemText(i)).ToList();

    /// <summary>Replaces the listed ids of a kind and keeps the selection when possible.</summary>
    public void SetItems(ContentKind kind, IReadOnlyList<string> ids)
    {
        var list = _lists[kind];
        var selected = list.GetSelectedItems().Length == 0 ? null : list.GetItemText(list.GetSelectedItems()[0]);
        list.Clear();
        foreach (var id in ids) list.AddItem(id);
        if (selected is not null)
        {
            var again = ids.ToList().IndexOf(selected);
            if (again >= 0) list.Select(again);
        }
    }

    /// <summary>Selects an item without raising <see cref="Opened"/> and shows its tab.</summary>
    public void Select(ContentKind kind, string id)
    {
        var index = ItemsOf(kind).ToList().IndexOf(id);
        if (index < 0) return;
        _lists[kind].Select(index);
        _tabs.CurrentTab = _lists.Keys.ToList().IndexOf(kind);
    }
}
#endif
