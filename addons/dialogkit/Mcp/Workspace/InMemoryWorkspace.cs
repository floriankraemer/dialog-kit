using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>Workspace kept in memory, for tests and previews. Applies the same id and path rules as the file system one.</summary>
public sealed class InMemoryWorkspace : IDialogWorkspace
{
    private readonly Dictionary<(ContentKind Kind, string Id), string> _content = new();
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

    public IReadOnlyList<string> List(ContentKind kind) =>
        _content.Keys.Where(k => k.Kind == kind).Select(k => k.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();

    public string? Read(ContentKind kind, string id) => _content.GetValueOrDefault((kind, WorkspacePaths.RequireId(id)));

    public void Write(ContentKind kind, string id, string json) => _content[(kind, WorkspacePaths.RequireId(id))] = json;

    public bool Delete(ContentKind kind, string id) => _content.Remove((kind, WorkspacePaths.RequireId(id)));

    public string? ReadFile(string relativePath)
    {
        WorkspacePaths.RequireFilePath(relativePath);
        return _files.GetValueOrDefault(relativePath);
    }

    public void WriteFile(string relativePath, string text)
    {
        WorkspacePaths.RequireFilePath(relativePath);
        _files[relativePath] = text;
    }
}
