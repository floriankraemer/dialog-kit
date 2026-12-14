using DialogKit.Mcp;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// <see cref="IProjectFiles"/> over the running Godot project: a <c>res://</c> path exists when Godot can load it as a
/// resource or open it as a file. Only plain <c>res://</c> paths without <c>..</c> or <c>.</c> segments are accepted.
/// </summary>
public sealed class GodotProjectFiles : IProjectFiles
{
    private const string Prefix = "res://";

    public bool Exists(string resPath)
    {
        if (!IsPlainResPath(resPath)) return false;
        return ResourceLoader.Exists(resPath) || FileAccess.FileExists(resPath);
    }

    /// <summary>True for <c>res://a/b.ext</c> style paths: no backslashes, colons, empty, <c>.</c> or <c>..</c> segments.</summary>
    public static bool IsPlainResPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith(Prefix, System.StringComparison.Ordinal)) return false;
        var rest = path[Prefix.Length..];
        if (rest.Length == 0 || rest.Contains('\\') || rest.Contains(':')) return false;
        foreach (var segment in rest.Split('/'))
            if (segment.Length == 0 || segment == "." || segment == "..") return false;
        return true;
    }
}
