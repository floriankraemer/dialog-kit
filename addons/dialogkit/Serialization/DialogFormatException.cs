using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Thrown when a content file is malformed, incomplete or written in a newer format than supported.</summary>
public sealed class DialogFormatException : DialogException
{
    /// <summary>JSON path of the offending value, e.g. <c>nodes[3].options[1].if</c>. "$" is the document root.</summary>
    public string Path { get; }

    public DialogFormatException(string path, string message) : base($"{path}: {message}")
    {
        Path = path;
    }
}
