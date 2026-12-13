using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Default <see cref="IDialogValidator"/>. Issue codes are stable and documented in docs/data-format.md.</summary>
public sealed class DialogValidator : IDialogValidator
{
    public IReadOnlyList<ValidationIssue> ValidateGraph(DialogGraph graph, IDialogContentProvider content, IHandlerRegistry registry, ValidationOptions? options = null) =>
        new GraphChecker(graph, content, registry, options ?? new ValidationOptions()).Run();

    public IReadOnlyList<ValidationIssue> ValidateAll(IDialogContentProvider content, IHandlerRegistry registry, ValidationOptions? options = null)
    {
        var issues = new List<ValidationIssue>();
        foreach (var graph in content.Graphs) issues.AddRange(ValidateGraph(graph, content, registry, options));
        foreach (var character in content.Characters) CheckCharacter(character, content, issues);
        foreach (var faction in content.Factions) CheckFaction(faction, content, issues);
        return issues;
    }

    private static void CheckCharacter(CharacterDef c, IDialogContentProvider content, List<ValidationIssue> issues)
    {
        if (c.FactionId is not null && content.GetFaction(c.FactionId) is null)
            issues.Add(new(IssueSeverity.Error, "unknown_faction", $"Character '{c.Id}' belongs to unknown faction '{c.FactionId}'.") { CharacterId = c.Id, FactionId = c.FactionId });
        if (c.DefaultDialogId is not null && content.GetGraph(c.DefaultDialogId) is null)
            issues.Add(new(IssueSeverity.Error, "missing_default_dialog", $"Character '{c.Id}' has default dialog '{c.DefaultDialogId}' which does not exist.") { CharacterId = c.Id });
    }

    private static void CheckFaction(FactionDef f, IDialogContentProvider content, List<ValidationIssue> issues)
    {
        foreach (var other in f.Relations.Keys.Where(k => content.GetFaction(k) is null))
            issues.Add(new(IssueSeverity.Error, "unknown_faction", $"Faction '{f.Id}' has a relation to unknown faction '{other}'.") { FactionId = f.Id });
    }
}
