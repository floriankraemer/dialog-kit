#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;
using DialogKit.Localization;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.Editor;

/// <summary>The "Character" tab: edits a <see cref="CharacterDef"/> or a <see cref="FactionDef"/> and saves it through the workspace.</summary>
[Tool]
public partial class ContentEditorView : FormBase
{
    private readonly IDialogSerializer _serializer = new DialogJsonSerializer();
    private IDialogWorkspace? _workspace;
    private EditorServices? _svc;
    private CharacterDef? _character;
    private FactionDef? _faction;
    private List<KeyValuePair<string, double>> _relations = new();

    public ContentEditorView()
    {
        Name = "Character";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    /// <summary>Raised after an item was written (so the browser can refresh).</summary>
    public event Action<ContentKind, string>? Saved;

    /// <summary>Id of the character or faction being edited.</summary>
    public string? EditedId => _character?.Id ?? _faction?.Id;

    internal void Bind(IDialogWorkspace workspace, EditorServices services)
    {
        _workspace = workspace;
        _svc = services;
        Rebuild();
    }

    /// <summary>Loads a character from the workspace into the form. Unknown ids show a hint.</summary>
    public void ShowCharacter(string? id)
    {
        _faction = null;
        _character = null;
        if (id is not null && _workspace?.Read(ContentKind.Character, id) is { } json)
        {
            try
            {
                _character = _serializer.ReadCharacter(json);
            }
            catch (DialogException)
            {
                // The form shows the hint below; the validator reports the broken file.
            }
        }
        Rebuild();
    }

    /// <summary>Loads a faction from the workspace into the form.</summary>
    public void ShowFaction(string? id)
    {
        _character = null;
        _faction = null;
        if (id is not null && _workspace?.Read(ContentKind.Faction, id) is { } json)
        {
            try
            {
                _faction = _serializer.ReadFaction(json);
                _relations = _faction.Relations.ToList();
            }
            catch (DialogException)
            {
                // See ShowCharacter.
            }
        }
        Rebuild();
    }

    /// <summary>Writes the edited item to the workspace.</summary>
    public void SaveNow() => Run(() =>
    {
        if (_character is not null)
        {
            _workspace!.Write(ContentKind.Character, _character.Id, _serializer.Write(_character));
            Saved?.Invoke(ContentKind.Character, _character.Id);
        }
        else if (_faction is not null)
        {
            var f = _faction with { Relations = _relations.ToDictionary(kv => kv.Key, kv => kv.Value) };
            _faction = f;
            _workspace!.Write(ContentKind.Faction, f.Id, _serializer.Write(f));
            Saved?.Invoke(ContentKind.Faction, f.Id);
        }
    });

    protected override void Build()
    {
        if (_svc is null) return;
        if (_character is not null) BuildCharacter(_character);
        else if (_faction is not null) BuildFaction(_faction);
        else AddChild(EditorUi.Note("Pick a character or faction in the content list (or give the graph a character) to edit it here."));
    }

    private void BuildCharacter(CharacterDef c)
    {
        void Set(Func<CharacterDef, CharacterDef> f) => Run(() => _character = f(_character!));
        AddChild(EditorUi.Header("Character '" + c.Id + "'"));
        AddChild(new LocalizedTextField("char_name", "name", c.Name, t => Set(x => x with { Name = t }), () => LocalizationKeys.Character(c.Id), multiline: false));
        AddChild(EditorUi.Row("faction", EditorUi.Picker("char_faction", _svc!.Content().Factions.Select(f => f.Id), c.FactionId, f => Set(x => x with { FactionId = f }), noneText: "(none)")));
        AddChild(EditorUi.Row("tags", EditorUi.Line("char_tags", string.Join(", ", c.Tags),
            v => Set(x => x with { Tags = v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() }), "comma separated")));
        AddChild(EditorUi.Row("default dialog", EditorUi.Picker("char_default_dialog", _svc.GraphIds, c.DefaultDialogId, d => Set(x => x with { DefaultDialogId = d }))));
        AddChild(EditorUi.Header("Persona"));
        Persona(c, "Description", p => p.Description, (p, v) => p with { Description = v });
        Persona(c, "Personality", p => p.Personality, (p, v) => p with { Personality = v });
        Persona(c, "SpeechStyle", p => p.SpeechStyle, (p, v) => p with { SpeechStyle = v });
        Persona(c, "Knowledge", p => p.Knowledge, (p, v) => p with { Knowledge = v });
        Persona(c, "Secrets", p => p.Secrets, (p, v) => p with { Secrets = v });
        Persona(c, "Goals", p => p.Goals, (p, v) => p with { Goals = v });
        Persona(c, "Boundaries", p => p.Boundaries, (p, v) => p with { Boundaries = v });
        AddChild(new Label { Text = "ExampleLines (one per line)" });
        AddChild(EditorUi.Multi("persona_ExampleLines", string.Join("\n", c.Persona.ExampleLines),
            v => Set(x => x with { Persona = x.Persona with { ExampleLines = v.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() } })));
        AddChild(EditorUi.Btn("save_content", "Save character", SaveNow));
    }

    private void Persona(CharacterDef c, string field, Func<Persona, string> get, Func<Persona, string, Persona> set)
    {
        AddChild(new Label { Text = field });
        AddChild(EditorUi.Multi("persona_" + field, get(c.Persona), v => Run(() => _character = _character! with { Persona = set(_character.Persona, v) })));
    }

    private void BuildFaction(FactionDef f)
    {
        AddChild(EditorUi.Header("Faction '" + f.Id + "'"));
        AddChild(new LocalizedTextField("fac_name", "name", f.Name, t => Run(() => _faction = _faction! with { Name = t }), () => LocalizationKeys.Faction(f.Id), multiline: false));
        AddChild(EditorUi.Header("Relations (-1 rival ... 1 ally)"));
        for (var i = 0; i < _relations.Count; i++)
        {
            var index = i;
            var row = new HBoxContainer { Name = "relation_" + i };
            row.AddChild(new Label { Text = _relations[i].Key, SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var weight = new SpinBox { Name = "relation_weight_" + i, MinValue = -1, MaxValue = 1, Step = 0.05, Value = _relations[i].Value };
            weight.ValueChanged += v => _relations[index] = new KeyValuePair<string, double>(_relations[index].Key, v);
            row.AddChild(weight);
            row.AddChild(EditorUi.Btn("relation_remove_" + i, "x", () =>
            {
                _relations.RemoveAt(index);
                Rebuild();
            }));
            AddChild(row);
        }
        var others = _svc!.Content().Factions.Select(x => x.Id).Where(id => id != f.Id && _relations.All(r => r.Key != id)).ToList();
        string? chosen = others.FirstOrDefault();
        var add = new HBoxContainer();
        add.AddChild(EditorUi.Picker("relation_new", others, chosen, id => chosen = id, allowNone: false));
        add.AddChild(EditorUi.Btn("relation_add", "Add relation", () =>
        {
            if (chosen is null) return;
            _relations.Add(new KeyValuePair<string, double>(chosen, 0.5));
            Rebuild();
        }));
        AddChild(add);
        AddChild(EditorUi.Btn("save_content", "Save faction", SaveNow));
    }
}
#endif
