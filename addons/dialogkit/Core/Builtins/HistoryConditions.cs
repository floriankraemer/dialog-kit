namespace DialogKit.Core;

/// <summary>True when the player visited a node at least <c>min</c> times.</summary>
public sealed class VisitedCondition : IConditionHandler
{
    public string Type => "visited";
    public string Description => "True when the player has visited a node at least the given number of times.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("node", ParamType.NodeRef, "Node id."),
        Args.Spec("graph", ParamType.DialogRef, "Graph id. Defaults to the current graph.", false),
        Args.Spec("min", ParamType.Integer, "Minimum visit count.", false, 1.0));

    public bool Evaluate(ParamBag p, DialogContext ctx)
    {
        var graph = p.GetStringOrNull("graph") is { Length: > 0 } g ? g : ctx.Graph.Id;
        return ctx.Services.Visits.GetVisitCount(ctx.PlayerId, graph, Args.Required(p, Type, "node")) >= p.GetInt("min", 1);
    }
}

/// <summary>True when the player chose an option before.</summary>
public sealed class OptionChosenCondition : IConditionHandler
{
    public string Type => "option_chosen";
    public string Description => "True when the player has chosen the option before.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("option", ParamType.String, "Option id."),
        Args.Spec("graph", ParamType.DialogRef, "Graph id. Defaults to the current graph.", false));

    public bool Evaluate(ParamBag p, DialogContext ctx)
    {
        var graph = p.GetStringOrNull("graph") is { Length: > 0 } g ? g : ctx.Graph.Id;
        return ctx.Services.Visits.WasOptionChosen(ctx.PlayerId, graph, Args.Required(p, Type, "option"));
    }
}

/// <summary>Passes with the given probability.</summary>
public sealed class RandomCondition : IConditionHandler
{
    public string Type => "random";
    public string Description => "True with the given probability (0 never, 1 always).";
    public ParamSchema Schema { get; } = ParamSchema.Of(Args.Spec("chance", ParamType.Number, "Probability in [0, 1]."));

    public bool Evaluate(ParamBag p, DialogContext ctx)
    {
        var chance = Args.RequiredNumber(p, Type, "chance");
        if (chance is < 0 or > 1) throw new DialogException($"'{Type}': chance must be within [0, 1] (got {chance}).");
        return ctx.Services.Random.NextDouble() < chance;
    }
}
