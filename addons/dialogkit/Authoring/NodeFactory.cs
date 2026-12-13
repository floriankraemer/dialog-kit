using System;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>Creates nodes with sensible defaults for each kind.</summary>
public static class NodeFactory
{
    /// <param name="kind">One of <see cref="NodeKinds.All"/>.</param>
    /// <param name="id">Node id.</param>
    /// <param name="customType">Handler type, required for <see cref="NodeKinds.Custom"/>.</param>
    /// <exception cref="DialogException">Unknown kind, or a custom node without type.</exception>
    public static DialogNode Create(string kind, string id, string? customType = null) => kind switch
    {
        NodeKinds.Line => new LineNode { Id = id },
        NodeKinds.Choice => new ChoiceNode { Id = id, Options = new[] { new DialogOption { Id = "opt_1" } } },
        NodeKinds.Branch => new BranchNode { Id = id },
        NodeKinds.Action => new ActionNode { Id = id },
        NodeKinds.Jump => new JumpNode { Id = id },
        NodeKinds.AiLine => new AiLineNode { Id = id },
        NodeKinds.End => new EndNode { Id = id },
        NodeKinds.Custom when !string.IsNullOrWhiteSpace(customType) => new CustomNode { Id = id, Type = customType },
        NodeKinds.Custom => throw new DialogException("A custom node needs a type (the id of a registered node handler)."),
        _ => throw new DialogException($"Unknown node kind '{kind}'. Known kinds: {string.Join(", ", NodeKinds.All)}."),
    };
}
