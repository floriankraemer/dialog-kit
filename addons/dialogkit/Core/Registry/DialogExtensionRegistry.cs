using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Default registry: collects handlers contributed by extensions and serves them to the runtime.
/// Handler types are unique per kind (condition, effect, node); lookups are case-sensitive.
/// </summary>
public sealed class DialogExtensionRegistry : IDialogExtensionRegistry, IHandlerRegistry
{
    private readonly Dictionary<string, IConditionHandler> _conditions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IEffectHandler> _effects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, INodeHandler> _nodes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _extensions = new(StringComparer.Ordinal);
    private readonly List<(string? Name, Action<DialogEvent> Listener)> _listeners = new();

    /// <summary>Creates a registry that already contains <see cref="BuiltinExtension"/>.</summary>
    public static DialogExtensionRegistry CreateWithBuiltins()
    {
        var registry = new DialogExtensionRegistry();
        registry.Use(new BuiltinExtension());
        return registry;
    }

    /// <summary>Creates a registry with the built-ins plus <paramref name="extensions"/>. An extension that fails to register throws.</summary>
    public static DialogExtensionRegistry CreateWith(IEnumerable<IDialogExtension> extensions)
    {
        var registry = CreateWithBuiltins();
        foreach (var extension in extensions) registry.Use(extension);
        return registry;
    }

    /// <summary>
    /// Creates a registry with the built-ins plus <paramref name="extensions"/>. An extension whose id or handler types clash
    /// with one already registered is reported in <paramref name="errors"/> and the rest still load, so a bad configuration
    /// cannot take the editor down. Handlers a failing extension added before the clash stay registered.
    /// </summary>
    public static DialogExtensionRegistry CreateWith(IEnumerable<IDialogExtension> extensions, out IReadOnlyList<string> errors)
    {
        var registry = CreateWithBuiltins();
        var list = new List<string>();
        foreach (var extension in extensions)
        {
            try { registry.Use(extension); }
            catch (DialogException e) { list.Add($"Extension '{extension.Id}' was skipped: {e.Message}"); }
        }
        errors = list;
        return registry;
    }

    /// <summary>Registers an extension. Each extension id may be used once.</summary>
    public DialogExtensionRegistry Use(IDialogExtension extension)
    {
        if (!_extensions.Add(extension.Id))
            throw new DialogException($"Extension '{extension.Id}' is already registered.");
        extension.Register(this);
        return this;
    }

    public void AddCondition(IConditionHandler handler) => Add(_conditions, "condition", handler.Type, handler);
    public void AddEffect(IEffectHandler handler) => Add(_effects, "effect", handler.Type, handler);
    public void AddNode(INodeHandler handler) => Add(_nodes, "node", handler.Type, handler);
    public void AddEventListener(string? name, Action<DialogEvent> listener) => _listeners.Add((name, listener));

    public IConditionHandler? GetCondition(string type) => _conditions.GetValueOrDefault(type);
    public IEffectHandler? GetEffect(string type) => _effects.GetValueOrDefault(type);
    public INodeHandler? GetNode(string type) => _nodes.GetValueOrDefault(type);

    public IReadOnlyCollection<IConditionHandler> Conditions => _conditions.Values;
    public IReadOnlyCollection<IEffectHandler> Effects => _effects.Values;
    public IReadOnlyCollection<INodeHandler> NodeHandlers => _nodes.Values;
    public IReadOnlyList<(string? Name, Action<DialogEvent> Listener)> EventListeners => _listeners;

    private static void Add<T>(Dictionary<string, T> map, string kind, string type, T handler)
    {
        if (!map.TryAdd(type, handler))
            throw new DialogException($"A {kind} handler '{type}' is already registered.");
    }
}
