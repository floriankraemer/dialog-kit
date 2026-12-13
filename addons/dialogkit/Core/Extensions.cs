using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>Kinds of parameter values. Reference kinds let editors offer pickers.</summary>
public enum ParamType
{
    String, Number, Integer, Bool,
    /// <summary>One of <see cref="ParamSpec.Choices"/>.</summary>
    Enum,
    CharacterRef, FactionRef, QuestRef, DialogRef, NodeRef, VariableRef, TierRef,
    /// <summary>Any value (list, map ...).</summary>
    Any,
}

public sealed record ParamSpec(string Name, ParamType Type, string Description = "", bool Required = true)
{
    public object? Default { get; init; }
    public IReadOnlyList<string> Choices { get; init; } = Array.Empty<string>();
}

/// <summary>Describes the parameters of a handler. Editors and MCP tool schemas are generated from it.</summary>
public sealed record ParamSchema(IReadOnlyList<ParamSpec> Params)
{
    public static readonly ParamSchema Empty = new(Array.Empty<ParamSpec>());
    public static ParamSchema Of(params ParamSpec[] specs) => new(specs);
}

/// <summary>Common description of a pluggable handler.</summary>
public interface IHandlerInfo
{
    /// <summary>Unique id used in content, e.g. "quest_state".</summary>
    string Type { get; }
    string Description { get; }
    ParamSchema Schema { get; }
}

public interface IConditionHandler : IHandlerInfo
{
    bool Evaluate(ParamBag parameters, DialogContext context);
}

public interface IEffectHandler : IHandlerInfo
{
    void Apply(ParamBag parameters, DialogContext context);
}

/// <summary>Executes a <see cref="CustomNode"/> and returns the next node id (null ends the dialog).</summary>
public interface INodeHandler : IHandlerInfo
{
    string? Execute(CustomNode node, DialogContext context);
}

/// <summary>Write side of the registry, handed to extensions.</summary>
public interface IDialogExtensionRegistry
{
    void AddCondition(IConditionHandler handler);
    void AddEffect(IEffectHandler handler);
    void AddNode(INodeHandler handler);
    /// <summary>Listens to events named <paramref name="name"/> (null = all) on every session's bus.</summary>
    void AddEventListener(string? name, Action<DialogEvent> listener);
}

/// <summary>Read side of the registry used by the runtime, validator, editor and MCP layer.</summary>
public interface IHandlerRegistry
{
    IConditionHandler? GetCondition(string type);
    IEffectHandler? GetEffect(string type);
    INodeHandler? GetNode(string type);
    IReadOnlyCollection<IConditionHandler> Conditions { get; }
    IReadOnlyCollection<IEffectHandler> Effects { get; }
    IReadOnlyCollection<INodeHandler> NodeHandlers { get; }
    IReadOnlyList<(string? Name, Action<DialogEvent> Listener)> EventListeners { get; }
}

/// <summary>A plugin. One extension usually groups related handlers (e.g. a game's inventory conditions).</summary>
public interface IDialogExtension
{
    string Id { get; }
    void Register(IDialogExtensionRegistry registry);
}

/// <summary>Evaluates a condition tree. Null expressions are true. Unknown types throw <see cref="UnknownHandlerException"/>.</summary>
public interface IConditionEvaluator
{
    bool Evaluate(ConditionExpr? expression, DialogContext context);
}

/// <summary>Applies effects in order. Unknown types throw <see cref="UnknownHandlerException"/>.</summary>
public interface IEffectRunner
{
    void Apply(IReadOnlyList<EffectDef> effects, DialogContext context);
}

public class DialogException : Exception
{
    public DialogException(string message) : base(message) { }
    public DialogException(string message, Exception inner) : base(message, inner) { }
}

public sealed class UnknownHandlerException : DialogException
{
    public string HandlerKind { get; }
    public string HandlerType { get; }
    public UnknownHandlerException(string kind, string type) : base($"Unknown {kind} type '{type}'.")
    {
        HandlerKind = kind;
        HandlerType = type;
    }
}
