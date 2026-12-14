using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>Editor position of a node. Kept out of the nodes so layout edits never touch logic.</summary>
public readonly record struct NodePosition(float X, float Y);

/// <summary>A dialog tree (actually a directed graph) for one conversation.</summary>
public sealed record DialogGraph
{
    public const int CurrentFormat = 1;

    public required string Id { get; init; }
    public int Format { get; init; } = CurrentFormat;
    /// <summary>Default speaker of the graph. Null for graphs not bound to one character.</summary>
    public string? CharacterId { get; init; }
    public required string EntryNodeId { get; init; }
    public IReadOnlyList<DialogNode> Nodes { get; init; } = Array.Empty<DialogNode>();
    /// <summary>Initial values of dialog-scoped variables (<see cref="VariableScope.Dialog"/>).</summary>
    public ParamBag LocalVariables { get; init; } = ParamBag.Empty;
    public IReadOnlyDictionary<string, NodePosition> Layout { get; init; } = new Dictionary<string, NodePosition>();

    public DialogNode? FindNode(string id) => Nodes.FirstOrDefault(n => n.Id == id);
}

/// <summary>Built-in node kind ids (the JSON "type" discriminator).</summary>
public static class NodeKinds
{
    public const string Line = "line";
    public const string Choice = "choice";
    public const string Branch = "branch";
    public const string Action = "action";
    public const string Jump = "jump";
    public const string AiLine = "ai_line";
    public const string End = "end";
    public const string Custom = "custom";

    public static readonly IReadOnlyList<string> All = new[] { Line, Choice, Branch, Action, Jump, AiLine, End, Custom };
}

/// <summary>Speaker ids with special meaning in <see cref="LineNode.Speaker"/>.</summary>
public static class Speakers
{
    /// <summary>The player character.</summary>
    public const string Player = "player";
    /// <summary>A narrator voice (no character).</summary>
    public const string Narrator = "narrator";
}

public abstract record DialogNode
{
    public required string Id { get; init; }
    /// <summary>The node kind id (see <see cref="NodeKinds"/>).</summary>
    public abstract string Kind { get; }
    /// <summary>Free note for authors. Never shown to players.</summary>
    public string Comment { get; init; } = "";
}

/// <summary>A spoken line. Speaker null means the graph character.</summary>
public sealed record LineNode : DialogNode
{
    public override string Kind => NodeKinds.Line;
    public string? Speaker { get; init; }
    public LocalizedText Text { get; init; } = LocalizedText.Empty;
    /// <summary>Explicit audio file for this text (may contain <c>{locale}</c>). Null = resolved from the text key by <see cref="IVoiceResolver"/>.</summary>
    public string? Voice { get; init; }
    public string? Next { get; init; }
}

/// <summary>The player picks one option. An optional prompt is shown above the options.</summary>
public sealed record ChoiceNode : DialogNode
{
    public override string Kind => NodeKinds.Choice;
    public LocalizedText? Prompt { get; init; }
    /// <summary>Explicit audio file for the prompt (may contain <c>{locale}</c>). Null = resolved from the prompt key.</summary>
    public string? PromptVoice { get; init; }
    public IReadOnlyList<DialogOption> Options { get; init; } = Array.Empty<DialogOption>();
}

public sealed record BranchRoute(ConditionExpr Condition, string Target);

/// <summary>Invisible routing: the first route whose condition holds wins, else <see cref="DefaultTarget"/>.</summary>
public sealed record BranchNode : DialogNode
{
    public override string Kind => NodeKinds.Branch;
    public IReadOnlyList<BranchRoute> Routes { get; init; } = Array.Empty<BranchRoute>();
    public string? DefaultTarget { get; init; }
}

/// <summary>Applies effects and publishes events, then continues to <see cref="Next"/>.</summary>
public sealed record ActionNode : DialogNode
{
    public override string Kind => NodeKinds.Action;
    public IReadOnlyList<EffectDef> Effects { get; init; } = Array.Empty<EffectDef>();
    public IReadOnlyList<EventDef> Events { get; init; } = Array.Empty<EventDef>();
    public string? Next { get; init; }
}

/// <summary>Continues in another graph (GraphId) and/or at another node. Null GraphId = same graph; null NodeId = entry.</summary>
public sealed record JumpNode : DialogNode
{
    public override string Kind => NodeKinds.Jump;
    public string? GraphId { get; init; }
    public string? NodeId { get; init; }
}

/// <summary>A line synthesized by an AI from the persona plus <see cref="Instruction"/>; falls back to authored text.</summary>
public sealed record AiLineNode : DialogNode
{
    public override string Kind => NodeKinds.AiLine;
    public string? Speaker { get; init; }
    /// <summary>What the line should achieve, e.g. "Greet the player, mention the missing caravan".</summary>
    public string Instruction { get; init; } = "";
    /// <summary>Used when no AI is configured, it fails or it times out. Must be authored.</summary>
    public LocalizedText Fallback { get; init; } = LocalizedText.Empty;
    public int MaxTokens { get; init; } = 200;
    /// <summary>Explicit audio file for the fallback text (may contain <c>{locale}</c>). Generated lines have no voice.</summary>
    public string? Voice { get; init; }
    public string? Next { get; init; }
}

/// <summary>Ends the dialog with an optional outcome id and events.</summary>
public sealed record EndNode : DialogNode
{
    public override string Kind => NodeKinds.End;
    public string? Outcome { get; init; }
    public IReadOnlyList<EventDef> Events { get; init; } = Array.Empty<EventDef>();
}

/// <summary>A node handled by a registered <see cref="INodeHandler"/> with id <see cref="Type"/>.</summary>
public sealed record CustomNode : DialogNode
{
    public override string Kind => NodeKinds.Custom;
    public required string Type { get; init; }
    public ParamBag Params { get; init; } = ParamBag.Empty;
    public string? Next { get; init; }
}

public enum OptionVisibility
{
    /// <summary>Option is hidden when its condition fails.</summary>
    Hide,
    /// <summary>Option is shown greyed out with <see cref="DialogOption.DisabledReason"/> when its condition fails.</summary>
    ShowDisabled,
}

public sealed record DialogOption
{
    public required string Id { get; init; }
    public LocalizedText Text { get; init; } = LocalizedText.Empty;
    /// <summary>Null = always available.</summary>
    public ConditionExpr? Condition { get; init; }
    public OptionVisibility Visibility { get; init; } = OptionVisibility.Hide;
    public LocalizedText? DisabledReason { get; init; }
    public IReadOnlyList<EffectDef> Effects { get; init; } = Array.Empty<EffectDef>();
    /// <summary>Events published when the option is chosen (outcomes other systems react to).</summary>
    public IReadOnlyList<EventDef> Events { get; init; } = Array.Empty<EventDef>();
    /// <summary>Next node. Null ends the dialog.</summary>
    public string? Target { get; init; }
    /// <summary>When true the option disappears after the player chose it once (per player).</summary>
    public bool OnceOnly { get; init; }
    /// <summary>Explicit audio file for the option text (may contain <c>{locale}</c>). Null = resolved from the text key by <see cref="IVoiceResolver"/>.</summary>
    public string? Voice { get; init; }
}

/// <summary>A game event declared in content. Name is free, e.g. "shop.open" or "quest.reward".</summary>
public sealed record EventDef(string Name, ParamBag Payload)
{
    public EventDef(string name) : this(name, ParamBag.Empty) { }
}

/// <summary>An effect invocation resolved through the registry by <see cref="Type"/>.</summary>
public sealed record EffectDef(string Type, ParamBag Params)
{
    public EffectDef(string type) : this(type, ParamBag.Empty) { }
}

/// <summary>Boolean expression tree over registered condition handlers.</summary>
public abstract record ConditionExpr;

public sealed record AllCondition(IReadOnlyList<ConditionExpr> Items) : ConditionExpr;
public sealed record AnyCondition(IReadOnlyList<ConditionExpr> Items) : ConditionExpr;
public sealed record NotCondition(ConditionExpr Item) : ConditionExpr;
/// <summary>A call to the condition handler registered as <see cref="Type"/>.</summary>
public sealed record LeafCondition(string Type, ParamBag Params) : ConditionExpr;
