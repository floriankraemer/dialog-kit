using System.Collections.Generic;
using DialogKit.Core;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// <see cref="ILocalizer"/> backed by Godot's <see cref="TranslationServer"/> (or one of its translation domains).
/// Looks the key up in the translations that match the requested locale, so it does not depend on the
/// server's current locale. Missing or empty translations yield <see cref="LocalizedText.Fallback"/>.
/// </summary>
public sealed class GodotLocalizer : ILocalizer
{
    private readonly string? _domain;

    /// <param name="domain">Translation domain name, or null/empty for the default domain.</param>
    public GodotLocalizer(string? domain = null) => _domain = string.IsNullOrEmpty(domain) ? null : domain;

    /// <inheritdoc />
    public string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null)
    {
        var result = Lookup(text.Key, locale);
        if (result.Length == 0) result = text.Fallback;
        return args is { Count: > 0 } ? Substitute(result, args) : result;
    }

    /// <inheritdoc />
    public bool HasKey(string key, string locale) => Lookup(key, locale).Length > 0;

    private string Lookup(string key, string locale)
    {
        if (key.Length == 0) return "";
        var found = _domain == null
            ? TranslationServer.FindTranslations(locale, false)
            : TranslationServer.GetOrAddDomain(_domain).FindTranslations(locale, false);
        foreach (var translation in found)
        {
            var message = translation?.GetMessage(key).ToString() ?? "";
            if (message.Length > 0 && message != key) return message;
        }
        return "";
    }

    private static string Substitute(string text, IReadOnlyDictionary<string, object?> args)
    {
        foreach (var kv in args) text = text.Replace("{" + kv.Key + "}", VariantConversion.Invariant(kv.Value));
        return text;
    }
}
