using System;
using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Mutable in-memory content store. Enumeration is ordered by id.</summary>
public sealed class DialogDatabase : IDialogContentProvider
{
    private readonly SortedDictionary<string, CharacterDef> _characters = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, FactionDef> _factions = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, DialogGraph> _graphs = new(StringComparer.Ordinal);

    public CharacterDef? GetCharacter(string id) => _characters.GetValueOrDefault(id);
    public FactionDef? GetFaction(string id) => _factions.GetValueOrDefault(id);
    public DialogGraph? GetGraph(string id) => _graphs.GetValueOrDefault(id);

    public IEnumerable<CharacterDef> Characters => _characters.Values;
    public IEnumerable<FactionDef> Factions => _factions.Values;
    public IEnumerable<DialogGraph> Graphs => _graphs.Values;

    public void AddOrReplace(CharacterDef character) => _characters[character.Id] = character;
    public void AddOrReplace(FactionDef faction) => _factions[faction.Id] = faction;
    public void AddOrReplace(DialogGraph graph) => _graphs[graph.Id] = graph;

    public bool RemoveCharacter(string id) => _characters.Remove(id);
    public bool RemoveFaction(string id) => _factions.Remove(id);
    public bool RemoveGraph(string id) => _graphs.Remove(id);
}
