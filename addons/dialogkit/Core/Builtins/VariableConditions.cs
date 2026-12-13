namespace DialogKit.Core;

/// <summary>Compares a variable with a value. Missing variables read as null.</summary>
public sealed class VarCondition : IConditionHandler
{
    public string Type => "var";
    public string Description => "Compares a variable to a value.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("scope", ParamType.Enum, "Variable scope.", false, "dialog", "global", "player", "character", "dialog"),
        Args.Spec("name", ParamType.VariableRef, "Variable name."),
        Args.Spec("op", ParamType.Enum, "Comparison operator.", false, "==", "<", "<=", "==", "!=", ">=", ">"),
        Args.Spec("value", ParamType.Any, "Value to compare with.", false));

    public bool Evaluate(ParamBag p, DialogContext ctx)
    {
        var actual = VariableAccess.Read(p, Type, ctx);
        p.TryGetValue("value", out var expected);
        return Comparison.Apply(p.GetString("op", "=="), actual, expected);
    }
}

/// <summary>True when a variable is truthy.</summary>
public sealed class FlagCondition : IConditionHandler
{
    public string Type => "flag";
    public string Description => "True when a flag variable is set (true, non-zero, non-empty).";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("scope", ParamType.Enum, "Variable scope.", false, "dialog", "global", "player", "character", "dialog"),
        Args.Spec("name", ParamType.VariableRef, "Flag name."));

    public bool Evaluate(ParamBag p, DialogContext ctx) => Truthiness.IsTruthy(VariableAccess.Read(p, Type, ctx));
}

internal static class VariableAccess
{
    public static VariableKey Key(ParamBag p, string handler, DialogContext ctx)
    {
        var scope = Args.Scope(p, handler);
        return new VariableKey(scope, VariableOwners.Resolve(scope, ctx), Args.Required(p, handler, "name"));
    }

    public static object? Read(ParamBag p, string handler, DialogContext ctx) =>
        ctx.Services.Variables.Get(Key(p, handler, ctx));
}
