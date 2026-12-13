using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DialogKit.Serialization;

/// <summary>The three kinds of content files.</summary>
public enum ContentKind { Character, Faction, Graph }

/// <summary>A content file: its path (for messages) and its text. Error is set instead of text when the file could not be read (for example too large).</summary>
public sealed record ContentFile(string Path, string Text, string? Error = null);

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

    /// <summary>Largest content file that is read (4 MiB); bigger files are reported instead.</summary>
    public const long MaxFileBytes = 4L * 1024 * 1024;

    /// <summary>The id a file name stands for (name without the kind suffix), or null when the suffix does not match.</summary>
    public static string? IdOf(ContentKind kind, string path)
    {
        var name = path[(path.LastIndexOfAny(new[] { (char)47, (char)92 }) + 1)..];
        var suffix = SuffixOf(kind);
        return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? name[..^suffix.Length] : null;
    }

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
        {
            var full = System.IO.Path.Combine(_root, rel);
            if (new FileInfo(full).Length > ContentFileNames.MaxFileBytes)
                yield return new ContentFile(rel, "", $"file is larger than {ContentFileNames.MaxFileBytes / (1024 * 1024)} MiB");
            else
                yield return new ContentFile(rel, File.ReadAllText(full));
        }
    }
}
