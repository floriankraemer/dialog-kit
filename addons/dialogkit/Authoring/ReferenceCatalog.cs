using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>Supplies the ids a reference-typed parameter field may choose from (for pickers and MCP hints).</summary>
public sealed class ReferenceCatalog
{
    private readonly IDialogContentProvider _content;
    private readonly IReadOnlyList<StandingTier> _tiers;

    public ReferenceCatalog(IDialogContentProvider content, IReadOnlyList<StandingTier> tiers)
    {
        _content = content;
        _tiers = tiers;
    }

    /// <summary>
    /// Ids for character, faction, dialog, node (nodes of <paramref name="current"/>) and tier references.
    /// Other types have no catalog (quests and variables belong to the game) and return an empty list.
    /// </summary>
    public IReadOnlyList<string> Options(ParamType type, DialogGraph? current) => type switch
    {
        ParamType.CharacterRef => _content.Characters.Select(c => c.Id).ToList(),
        ParamType.FactionRef => _content.Factions.Select(f => f.Id).ToList(),
        ParamType.DialogRef => _content.Graphs.Select(g => g.Id).ToList(),
        ParamType.NodeRef => current?.Nodes.Select(n => n.Id).ToList() ?? new List<string>(),
        ParamType.TierRef => _tiers.Select(t => t.Id).ToList(),
        _ => new List<string>(),
    };
}
