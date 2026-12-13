using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// <see cref="IDialogWorkspace"/> over a <c>res://</c> or <c>user://</c> folder. Content ids are validated with
/// <see cref="ContentIds"/> and file names follow <see cref="ContentFileNames"/>; auxiliary files (<c>.csv</c>, <c>.json</c>)
/// are only reachable through relative paths made of valid ids. Anything else is rejected with <see cref="DialogException"/>.
/// </summary>
public sealed class GodotWorkspace : IDialogWorkspace
{
    private static readonly string[] AuxExtensions = { ".csv", ".json" };

    private readonly string _root;

    /// <param name="root">Content folder such as <c>res://dialog</c>. It is created on first write.</param>
    public GodotWorkspace(string root)
    {
        if (string.IsNullOrWhiteSpace(root)) throw new DialogException("The content root must not be empty.");
        _root = root.Replace('\\', '/').TrimEnd('/');
    }

    /// <summary>The content root folder.</summary>
    public string Root => _root;

    /// <inheritdoc />
    public IReadOnlyList<string> List(ContentKind kind)
    {
        var suffix = ContentFileNames.SuffixOf(kind);
        using var dir = DirAccess.Open(_root);
        if (dir == null) return Array.Empty<string>();
        return dir.GetFiles()
            .Where(f => f.EndsWith(suffix, StringComparison.Ordinal))
            .Select(f => f[..^suffix.Length])
            .Where(ContentIds.IsValid)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
    }

    /// <inheritdoc />
    public string? Read(ContentKind kind, string id)
    {
        var path = PathOf(kind, id);
        return FileAccess.FileExists(path) ? FileAccess.GetFileAsString(path) : null;
    }

    /// <inheritdoc />
    public void Write(ContentKind kind, string id, string json) => WriteText(PathOf(kind, id), json);

    /// <inheritdoc />
    public bool Delete(ContentKind kind, string id)
    {
        var path = PathOf(kind, id);
        if (!FileAccess.FileExists(path)) return false;
        using var dir = DirAccess.Open(_root);
        return dir != null && dir.Remove(ContentFileNames.For(kind, id)) == Error.Ok;
    }

    /// <inheritdoc />
    public string? ReadFile(string relativePath)
    {
        var path = AuxPath(relativePath);
        return FileAccess.FileExists(path) ? FileAccess.GetFileAsString(path) : null;
    }

    /// <inheritdoc />
    public void WriteFile(string relativePath, string text) => WriteText(AuxPath(relativePath), text);

    private string PathOf(ContentKind kind, string id)
    {
        if (!ContentIds.IsValid(id))
            throw new DialogException($"'{id}' is not a valid content id. Use 1-{ContentIds.MaxLength} characters of a-z, 0-9, '-', '_' and '.', not starting with '.'.");
        return _root + "/" + ContentFileNames.For(kind, id);
    }

    private string AuxPath(string relativePath)
    {
        var segments = (relativePath ?? "").Split('/');
        var ok = relativePath is { Length: > 0 } && segments.All(ContentIds.IsValid);
        var last = segments[^1];
        var ext = AuxExtensions.FirstOrDefault(e => last.EndsWith(e, StringComparison.Ordinal));
        if (!ok || ext is null || !ContentIds.IsValid(last[..^ext.Length]))
            throw new DialogException($"'{relativePath}' is not an allowed file path. Use a relative path of valid ids ending in .csv or .json.");
        return _root + "/" + relativePath;
    }

    private static void WriteText(string path, string text)
    {
        var folder = path[..path.LastIndexOf('/')];
        var made = DirAccess.MakeDirRecursiveAbsolute(folder);
        if (made != Error.Ok && made != Error.AlreadyExists) throw new DialogException($"Cannot create folder '{folder}': {made}.");
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file == null) throw new DialogException($"Cannot write '{path}': {FileAccess.GetOpenError()}.");
        file.StoreString(text);
    }
}
