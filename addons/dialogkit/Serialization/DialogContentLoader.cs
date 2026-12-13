using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Database plus the problems found while loading it.</summary>
public sealed record LoadResult(DialogDatabase Database, IReadOnlyList<ValidationIssue> Issues);

/// <summary>Fills a <see cref="DialogDatabase"/> from an <see cref="IContentSource"/>. Broken files are reported, not fatal.</summary>
public static class DialogContentLoader
{
    public const string ParseErrorCode = "parse_error";
    public const string DuplicateIdCode = "duplicate_id";
    public const string IdMismatchCode = "id_mismatch";

    public static LoadResult Load(IContentSource source, IDialogSerializer serializer)
    {
        var db = new DialogDatabase();
        var issues = new List<ValidationIssue>();
        foreach (var file in source.ReadAll())
        {
            if (ContentFileNames.KindOf(file.Path) is not { } kind) continue;
            if (file.Error is not null)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Error, ParseErrorCode, $"{file.Path}: {file.Error}"));
                continue;
            }
            try
            {
                Add(db, issues, kind, file, serializer);
            }
            catch (DialogFormatException e)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Error, ParseErrorCode, $"{file.Path}: {e.Message}"));
            }
        }
        return new LoadResult(db, issues);
    }

    private static void Add(DialogDatabase db, List<ValidationIssue> issues, ContentKind kind, ContentFile file, IDialogSerializer s)
    {
        switch (kind)
        {
            case ContentKind.Character:
                var c = s.ReadCharacter(file.Text);
                if (Mismatch(issues, kind, file, c.Id)) break;
                if (db.GetCharacter(c.Id) is not null) issues.Add(Duplicate(kind, c.Id, file) with { CharacterId = c.Id });
                else db.AddOrReplace(c);
                break;
            case ContentKind.Faction:
                var f = s.ReadFaction(file.Text);
                if (Mismatch(issues, kind, file, f.Id)) break;
                if (db.GetFaction(f.Id) is not null) issues.Add(Duplicate(kind, f.Id, file) with { FactionId = f.Id });
                else db.AddOrReplace(f);
                break;
            default:
                var g = s.ReadGraph(file.Text);
                if (Mismatch(issues, kind, file, g.Id)) break;
                if (db.GetGraph(g.Id) is not null) issues.Add(Duplicate(kind, g.Id, file) with { GraphId = g.Id });
                else db.AddOrReplace(g);
                break;
        }
    }

    /// <summary>True (and an issue) when the file name id differs from the id inside the JSON.</summary>
    private static bool Mismatch(List<ValidationIssue> issues, ContentKind kind, ContentFile file, string jsonId)
    {
        var fileId = ContentFileNames.IdOf(kind, file.Path);
        if (fileId is null || fileId == jsonId) return false;
        issues.Add(new ValidationIssue(IssueSeverity.Error, IdMismatchCode,
            $"{file.Path}: file id '{fileId}' does not match the {kind.ToString().ToLowerInvariant()} id '{jsonId}' inside; the file is skipped."));
        return true;
    }

    private static ValidationIssue Duplicate(ContentKind kind, string id, ContentFile file) =>
        new(IssueSeverity.Error, DuplicateIdCode, $"{file.Path}: duplicate {kind.ToString().ToLowerInvariant()} id '{id}'; the first definition is kept.");
}
