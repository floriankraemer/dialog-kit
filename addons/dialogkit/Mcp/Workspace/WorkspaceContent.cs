using System.Collections.Generic;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>Loads everything in an <see cref="IDialogWorkspace"/> into a <see cref="DialogDatabase"/>.</summary>
public static class WorkspaceContent
{
    /// <summary>Reads all characters, factions and dialogs. Broken files are reported as issues, not thrown.</summary>
    public static LoadResult Load(IDialogWorkspace workspace, IDialogSerializer serializer) =>
        DialogContentLoader.Load(new WorkspaceSource(workspace), serializer);

    private sealed class WorkspaceSource : IContentSource
    {
        private readonly IDialogWorkspace _workspace;

        public WorkspaceSource(IDialogWorkspace workspace) => _workspace = workspace;

        public IEnumerable<ContentFile> ReadAll()
        {
            foreach (var kind in new[] { ContentKind.Character, ContentKind.Faction, ContentKind.Graph })
                foreach (var id in _workspace.List(kind))
                    if (_workspace.Read(kind, id) is { } text)
                        yield return new ContentFile(ContentFileNames.For(kind, id), text);
        }
    }
}
