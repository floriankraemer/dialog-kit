using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>
/// Workspace over a folder. Content files use the <see cref="ContentFileNames"/> convention and may sit in sub folders
/// (like <see cref="FileSystemContentSource"/> reads them); new files go to the root. Writes go to a temporary file that
/// is then moved over the target, so a crash never leaves a half written file. Nothing outside the root is touched.
/// </summary>
public sealed class FileSystemWorkspace : IDialogWorkspace
{
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly string _root;

    /// <param name="root">Content root. Created on the first write when missing.</param>
    public FileSystemWorkspace(string root)
    {
        _root = Path.GetFullPath(root ?? throw new ArgumentNullException(nameof(root)));
    }

    /// <summary>The absolute content root.</summary>
    public string Root => _root;

    private static readonly EnumerationOptions Recursive = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
    };

    public IReadOnlyList<string> List(ContentKind kind)
    {
        if (!Directory.Exists(_root)) return Array.Empty<string>();
        return Directory.EnumerateFiles(_root, "*" + ContentFileNames.SuffixOf(kind), Recursive)
            .Select(p => ContentFileNames.IdOf(kind, p))
            .Where(id => id is not null && ContentIds.IsValid(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
    }

    public string? Read(ContentKind kind, string id)
    {
        var path = Find(kind, WorkspacePaths.RequireId(id));
        return path is null ? null : ReadChecked(path);
    }

    public void Write(ContentKind kind, string id, string json)
    {
        WorkspacePaths.RequireId(id);
        WriteAtomic(Find(kind, id) ?? Path.Combine(_root, ContentFileNames.For(kind, id)), json);
    }

    public bool Delete(ContentKind kind, string id)
    {
        var path = Find(kind, WorkspacePaths.RequireId(id));
        if (path is null) return false;
        RejectLinks(path);
        File.Delete(path);
        return true;
    }

    public string? ReadFile(string relativePath)
    {
        var path = Resolve(relativePath);
        return File.Exists(path) ? ReadChecked(path) : null;
    }

    public void WriteFile(string relativePath, string text) => WriteAtomic(Resolve(relativePath), text);

    private string? Find(ContentKind kind, string id)
    {
        if (!Directory.Exists(_root)) return null;
        var name = ContentFileNames.For(kind, id);
        var direct = Path.Combine(_root, name);
        if (File.Exists(direct)) return direct;
        return Directory.EnumerateFiles(_root, name, Recursive)
            .OrderBy(p => p, StringComparer.Ordinal)
            .FirstOrDefault(p => string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase));
    }

    private string Resolve(string relativePath)
    {
        var segments = WorkspacePaths.RequireFilePath(relativePath);
        var full = Path.GetFullPath(Path.Combine(_root, Path.Combine(segments)));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new DialogException($"'{relativePath}' leaves the content root.");
        return full;
    }

    /// <summary>Reads a file after checking links and the size cap (<see cref="ContentFileNames.MaxFileBytes"/>).</summary>
    private string ReadChecked(string path)
    {
        RejectLinks(path);
        if (new FileInfo(path).Length > ContentFileNames.MaxFileBytes)
            throw new DialogException($"'{Path.GetRelativePath(_root, path).Replace('\\', '/')}' is larger than {ContentFileNames.MaxFileBytes / (1024 * 1024)} MiB.");
        return File.ReadAllText(path);
    }

    /// <summary>Rejects any existing directory or file between the root and <paramref name="target"/> that is a symlink or reparse point.</summary>
    private void RejectLinks(string target)
    {
        var relative = Path.GetRelativePath(_root, target);
        var current = _root;
        foreach (var segment in relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (!info.Exists) break;
            if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new DialogException($"'{relative.Replace('\\', '/')}' passes through a symbolic link or junction, which is not allowed.");
        }
    }

    private void WriteAtomic(string target, string text)
    {
        RejectLinks(target);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text, Utf8);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
