using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Built-in placeholder values: <c>{character}</c> (localized name of the character spoken to, empty without one),
/// <c>{player}</c> (player id) and every dialog-scoped variable declared by the graph, by its plain name.
/// </summary>
public sealed class DefaultTextArguments : ITextArgumentsProvider
{
    public static readonly DefaultTextArguments Instance = new();

    /// <summary>Builds the arguments for one text: defaults first, then each game provider.</summary>
    public static IReadOnlyDictionary<string, object?> Build(DialogContext context)
    {
        var args = new Dictionary<string, object?>();
        Instance.Contribute(context, args);
        foreach (var provider in context.Services.TextArguments) provider.Contribute(context, args);
        return args;
    }

    /// <inheritdoc />
    public void Contribute(DialogContext context, IDictionary<string, object?> args)
    {
        foreach (var (name, _) in context.Graph.LocalVariables)
            args[name] = context.Services.Variables.Get(new VariableKey(VariableScope.Dialog, context.SessionId, name));
        args["character"] = context.Character is { } c ? context.Services.Localizer.Translate(c.Name, context.Locale) : "";
        args["player"] = context.PlayerId;
    }
}
