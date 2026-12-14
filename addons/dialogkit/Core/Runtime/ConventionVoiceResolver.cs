using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Default <see cref="IVoiceResolver"/>: builds candidate paths from a pattern and returns the first that exists.
/// Pattern tokens: <c>{locale}</c>, <c>{key}</c>, <c>{speaker}</c>, <c>{graph}</c>, <c>{node}</c>, <c>{option}</c>.
/// Locale order: the request locale, its language part ("de_AT" → "de"), then <c>fallbackLocale</c>.
/// Each candidate is tried with every extension unless the pattern already ends in one.
/// An explicit <see cref="VoiceRequest.Override"/> replaces the pattern (same tokens, same locale order).
/// An empty text key and no override resolves to null.
/// </summary>
public sealed class ConventionVoiceResolver : IVoiceResolver
{
    public const string DefaultPattern = "res://voice/{locale}/{key}";
    public static readonly IReadOnlyList<string> DefaultExtensions = new[] { ".ogg", ".wav", ".mp3" };

    private readonly Func<string, bool> _exists;

    /// <param name="exists">File probe (Godot: ResourceLoader.Exists / FileAccess.FileExists; tests: a set).</param>
    public ConventionVoiceResolver(Func<string, bool> exists, string pattern = DefaultPattern, string? fallbackLocale = null, IReadOnlyList<string>? extensions = null)
    {
        _exists = exists ?? throw new ArgumentNullException(nameof(exists));
        Pattern = pattern;
        FallbackLocale = fallbackLocale;
        Extensions = extensions ?? DefaultExtensions;
    }

    public string Pattern { get; }
    public string? FallbackLocale { get; }
    public IReadOnlyList<string> Extensions { get; }

    public string? Resolve(VoiceRequest request) => throw new NotImplementedException();
}
