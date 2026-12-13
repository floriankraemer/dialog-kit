using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DialogKit.Serialization;

/// <summary>The three kinds of content files.</summary>
public enum ContentKind { Character, Faction, Graph }

/// <summary>A content file: its path (for messages) and its text.</summary>
public sealed record ContentFile(string Path, string Text);

/// <summary>Where content files come from (a folder, a Godot resource directory, test data ...).</summary>
public interface IContentSource
{
    IEnumerable<ContentFile> ReadAll();
}

/// <summary>File naming convention: <c>{id}.character.json</c>, <c>{id}.faction.json</c>, <c>{id}.dialog.json</c>.</summary>
public static class ContentFileNames
{
    public const string CharacterSuffix = ".character.json";
    public const string FactionSuffix = ".faction.json";
    public const string GraphSuffix = ".dialog.json";

    public static string For(ContentKind kind, string id) => id + SuffixOf(kind);

    public static string SuffixOf(ContentKind kind) => kind switch
    {
        ContentKind.Character => CharacterSuffix,
        ContentKind.Faction => FactionSuffix,
        ContentKind.Graph => GraphSuffix,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Kind of the file with this name, or null when it is not a content file.</summary>
    public static ContentKind? KindOf(string path)
    {
        foreach (var kind in Enum.GetValues<ContentKind>())
            if (path.EndsWith(SuffixOf(kind), StringComparison.OrdinalIgnoreCase)) return kind;
        return null;
    }
}

/// <summary>Reads all content files below a root folder, recursively. Paths are relative to the root with '/' separators.</summary>
public sealed class FileSystemContentSource : IContentSource
{
    private readonly string _root;

    public FileSystemContentSource(string root) => _root = root;

    public IEnumerable<ContentFile> ReadAll()
    {
        if (!Directory.Exists(_root)) yield break;
        var paths = Directory.EnumerateFiles(_root, "*.json", SearchOption.AllDirectories)
            .Where(p => ContentFileNames.KindOf(p) is not null)
            .Select(p => System.IO.Path.GetRelativePath(_root, p).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.Ordinal);
        foreach (var rel in paths)
            yield return new ContentFile(rel, File.ReadAllText(System.IO.Path.Combine(_root, rel)));
    }
}
