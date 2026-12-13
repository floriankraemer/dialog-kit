using System;
using System.Linq;

namespace DialogKit.Core;

/// <summary>Parameter access helpers for built-in handlers; all failures are <see cref="DialogException"/>s.</summary>
internal static class Args
{
    public static string Required(ParamBag p, string handler, string key)
    {
        var v = p.GetStringOrNull(key);
        if (string.IsNullOrEmpty(v)) throw new DialogException($"'{handler}' requires parameter '{key}'.");
        return v;
    }

    public static double RequiredNumber(ParamBag p, string handler, string key)
    {
        if (!p.TryGetValue(key, out var v) || v is null) throw new DialogException($"'{handler}' requires parameter '{key}'.");
        return p.GetDouble(key);
    }

    /// <summary>Returns the string value or <paramref name="fallback"/>; rejects values outside <paramref name="allowed"/>.</summary>
    public static string Choice(ParamBag p, string handler, string key, string fallback, params string[] allowed)
    {
        var v = p.GetString(key, fallback);
        if (v.Length == 0) v = fallback;
        if (!allowed.Contains(v))
            throw new DialogException($"'{handler}' parameter '{key}' must be one of {string.Join(", ", allowed)} (got '{v}').");
        return v;
    }

    public static VariableScope Scope(ParamBag p, string handler)
    {
        try { return VariableScopes.Parse(p.GetString("scope")); }
        catch (DialogException e) { throw new DialogException($"'{handler}': {e.Message}", e); }
    }

    /// <summary>The character id in <paramref name="key"/>, or the context character's id.</summary>
    public static string CharacterId(ParamBag p, string handler, string key, DialogContext ctx)
    {
        var id = p.GetStringOrNull(key);
        if (!string.IsNullOrEmpty(id)) return id;
        return ctx.Character?.Id ?? throw new DialogException($"'{handler}': no '{key}' given and the dialog has no character.");
    }

    public static CharacterDef Character(ParamBag p, string handler, string key, DialogContext ctx)
    {
        var id = CharacterId(p, handler, key, ctx);
        if (ctx.Character?.Id == id) return ctx.Character;
        return ctx.Services.Content.GetCharacter(id) ?? throw new DialogException($"'{handler}': unknown character '{id}'.");
    }

    /// <summary>The faction id in <paramref name="key"/>, or the context character's faction.</summary>
    public static string FactionId(ParamBag p, string handler, string key, DialogContext ctx)
    {
        var id = p.GetStringOrNull(key);
        if (!string.IsNullOrEmpty(id)) return id;
        return ctx.Character?.FactionId ?? throw new DialogException($"'{handler}': no '{key}' given and the dialog character has no faction.");
    }

    public static ParamSpec Spec(string name, ParamType type, string description, bool required = true, object? @default = null, params string[] choices) =>
        new(name, type, description, required) { Default = @default, Choices = choices };
}
