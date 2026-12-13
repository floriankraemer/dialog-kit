#if TOOLS
using System.Collections.Generic;
using DialogKit.Mcp;
using DialogKit.Serialization;

namespace DialogKit.Editor;

/// <summary>Reads every content item of an <see cref="IDialogWorkspace"/> as content files (so the loader and validator can run on it).</summary>
internal sealed class WorkspaceContentSource : IContentSource
{
    private readonly IDialogWorkspace _workspace;

    public WorkspaceContentSource(IDialogWorkspace workspace) => _workspace = workspace;

    public IEnumerable<ContentFile> ReadAll()
    {
        foreach (var kind in new[] { ContentKind.Character, ContentKind.Faction, ContentKind.Graph })
            foreach (var id in _workspace.List(kind))
                if (_workspace.Read(kind, id) is { } text)
                    yield return new ContentFile(ContentFileNames.For(kind, id), text);
    }
}
#endif
