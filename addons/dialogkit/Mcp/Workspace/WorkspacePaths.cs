using System;
using DialogKit.Authoring;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>
/// Validation shared by all workspaces. Ids go through <see cref="ContentIds"/>; auxiliary file paths must be relative,
/// use '/' separators, consist of valid id segments (so no <c>..</c>, no drive letters, no empty segments) and end in
/// <c>.csv</c> or <c>.json</c>.
/// </summary>
internal static class WorkspacePaths
{
    private static readonly string[] AllowedExtensions = { ".csv", ".json" };

    /// <summary>Returns <paramref name="id"/> when it is a valid content id.</summary>
    /// <exception cref="DialogException">The id is not valid.</exception>
    public static string RequireId(string? id) =>
        ContentIds.IsValid(id)
            ? id!
            : throw new DialogException($"'{id}' is not a valid id. Use 1-{ContentIds.MaxLength} characters of a-z, 0-9, '-', '_' and '.', not starting with '.'.");

    /// <summary>Returns the segments of a valid relative file path.</summary>
    /// <exception cref="DialogException">The path is not allowed.</exception>
    public static string[] RequireFilePath(string? path)
    {
        var segments = path is null || path.Contains('\\') ? Array.Empty<string>() : path.Split('/');
        var ok = segments.Length > 0 && Array.TrueForAll(segments, ContentIds.IsValid);
        if (ok)
        {
            var name = segments[^1];
            var dot = name.LastIndexOf('.');
            ok = dot > 0 && Array.IndexOf(AllowedExtensions, name[dot..]) >= 0;
        }
        if (!ok)
            throw new DialogException($"'{path}' is not an allowed file path. Use a relative path with '/' separators, segments of a-z, 0-9, '-', '_' and '.', ending in .csv or .json.");
        return segments;
    }
}
