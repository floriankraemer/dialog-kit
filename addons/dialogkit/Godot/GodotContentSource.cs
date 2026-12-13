using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Reads content files (<c>*.character.json</c>, <c>*.faction.json</c>, <c>*.dialog.json</c>) below a
/// <c>res://</c> or <c>user://</c> folder, recursively. Paths are relative to the root with '/' separators.
/// </summary>
public sealed class GodotContentSource : IContentSource
{
    private readonly string _root;

    public GodotContentSource(string root) => _root = root.TrimEnd('/');

    /// <inheritdoc />
    public IEnumerable<ContentFile> ReadAll()
    {
        var paths = new List<string>();
        Collect("", paths);
        foreach (var rel in paths.OrderBy(p => p, StringComparer.Ordinal))
        {
            var text = FileAccess.GetFileAsString(_root + "/" + rel);
            yield return new ContentFile(rel, text);
        }
    }

    private void Collect(string relDir, List<string> into)
    {
        using var dir = DirAccess.Open(relDir.Length == 0 ? _root : _root + "/" + relDir);
        if (dir == null) return;
        var prefix = relDir.Length == 0 ? "" : relDir + "/";
        foreach (var file in dir.GetFiles())
            if (ContentFileNames.KindOf(file) is not null) into.Add(prefix + file);
        foreach (var sub in dir.GetDirectories()) Collect(prefix + sub, into);
    }
}
