#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;

namespace DialogKit.Editor;

/// <summary>What the form widgets need to know about the project: handlers, content and the graph being edited.</summary>
internal sealed class EditorServices
{
    public EditorServices(IHandlerRegistry registry, Func<IDialogContentProvider> content, Func<DialogGraph?> currentGraph)
    {
        Registry = registry;
        Content = content;
        CurrentGraph = currentGraph;
    }

    public IHandlerRegistry Registry { get; }
    public Func<IDialogContentProvider> Content { get; }
    public Func<DialogGraph?> CurrentGraph { get; }

    /// <summary>The locale the preview uses; the voice fields resolve their files for it.</summary>
    public Func<string> PreviewLocale { get; set; } = () => "en";

    public ReferenceCatalog Catalog => new(Content(), StandingTiers.Default);

    public IReadOnlyList<string> Options(ParamType type) => Catalog.Options(type, CurrentGraph());

    public IReadOnlyList<string> CharacterIds => Content().Characters.Select(c => c.Id).ToList();

    public IReadOnlyList<string> GraphIds => Content().Graphs.Select(c => c.Id).ToList();

    public IReadOnlyList<string> NodeIds => CurrentGraph()?.Nodes.Select(n => n.Id).ToList() ?? new List<string>();
}
#endif
