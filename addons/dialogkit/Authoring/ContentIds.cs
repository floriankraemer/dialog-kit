using System;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>
/// Rules for ids that become file names (graphs, characters, factions). Editors and the MCP workspace use them to
/// keep content inside the content root: only <c>a-z 0-9 - _ .</c>, 1 to 64 characters, no leading dot.
/// </summary>
public static class ContentIds
{
    /// <summary>Longest accepted id.</summary>
    public const int MaxLength = 64;

    /// <summary>True when <paramref name="id"/> is safe to use as a file name and content id.</summary>
    public static bool IsValid(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxLength || id[0] == '.') return false;
        foreach (var c in id)
            if (!(c is >= 'a' and <= 'z' || c is >= '0' and <= '9' || c is '-' or '_' or '.')) return false;
        return true;
    }

    /// <summary>Trims and lower-cases <paramref name="raw"/>; the result is always valid.</summary>
    /// <exception cref="DialogException">The normalized text is not a valid id (for example it contains a path separator).</exception>
    public static string Normalize(string raw)
    {
        var id = (raw ?? "").Trim().ToLowerInvariant();
        if (!IsValid(id))
            throw new DialogException($"'{raw}' is not a valid id. Use 1-{MaxLength} characters of a-z, 0-9, '-', '_' and '.', not starting with '.'.");
        return id;
    }
}
