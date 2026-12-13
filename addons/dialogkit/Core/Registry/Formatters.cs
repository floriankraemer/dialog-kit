using System.Collections;
using System.Globalization;
using System.Linq;

namespace DialogKit.Core;

/// <summary>Compact human-readable rendering of condition trees (editor chips, MCP output).</summary>
public static class ConditionFormatter
{
    /// <summary>E.g. <c>all(quest_state(quest=q1, state=active), not(flag(name=met)))</c>; null is "always".</summary>
    public static string Format(ConditionExpr? expression) => expression switch
    {
        null => "always",
        AllCondition a => $"all({string.Join(", ", a.Items.Select(Format))})",
        AnyCondition a => $"any({string.Join(", ", a.Items.Select(Format))})",
        NotCondition n => $"not({Format(n.Item)})",
        LeafCondition l => $"{l.Type}({ValueFormatter.FormatParams(l.Params)})",
        _ => expression.GetType().Name,
    };
}

/// <summary>Compact rendering of an effect call, e.g. <c>change_standing(delta=5)</c>.</summary>
public static class EffectFormatter
{
    public static string Format(EffectDef effect) => $"{effect.Type}({ValueFormatter.FormatParams(effect.Params)})";
}

internal static class ValueFormatter
{
    public static string FormatParams(ParamBag p) => string.Join(", ", p.Select(kv => $"{kv.Key}={FormatValue(kv.Value)}"));

    private static string FormatValue(object? v) => v switch
    {
        null => "null",
        bool b => b ? "true" : "false",
        double d => d.ToString("G", CultureInfo.InvariantCulture),
        ParamBag bag => "{" + FormatParams(bag) + "}",
        string s => s,
        IEnumerable e => "[" + string.Join(", ", e.Cast<object?>().Select(FormatValue)) + "]",
        _ => v.ToString() ?? "",
    };
}
