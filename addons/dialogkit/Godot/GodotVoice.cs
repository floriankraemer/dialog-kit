using System;
using DialogKit.Core;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Godot glue for voice lines: reads the voice project settings and builds the default
/// <see cref="ConventionVoiceResolver"/> that probes files with <see cref="ResourceLoader.Exists(string, string)"/>.
/// </summary>
public static class GodotVoice
{
    /// <summary>Project setting holding the voice path pattern (tokens <c>{locale}</c>, <c>{key}</c>, <c>{speaker}</c>, <c>{graph}</c>, <c>{node}</c>, <c>{option}</c>).</summary>
    public const string PatternSetting = "dialogkit/voice_pattern";

    /// <summary>Project setting holding the locale tried last (empty = none).</summary>
    public const string FallbackLocaleSetting = "dialogkit/voice_fallback_locale";

    /// <summary>
    /// Replaces how <see cref="CreateResolver"/> builds its result. Tests and editor tools set it; null restores the default.
    /// </summary>
    public static Func<IVoiceResolver>? ResolverOverride { get; set; }

    /// <summary>The configured pattern (the default when the setting is missing or blank).</summary>
    public static string Pattern()
    {
        var value = ProjectSettings.GetSetting(PatternSetting, ConventionVoiceResolver.DefaultPattern).AsString().Trim();
        return value.Length == 0 ? ConventionVoiceResolver.DefaultPattern : value;
    }

    /// <summary>The configured fallback locale, or null when none is set.</summary>
    public static string? FallbackLocale()
    {
        var value = ProjectSettings.GetSetting(FallbackLocaleSetting, "").AsString().Trim();
        return value.Length == 0 ? null : value;
    }

    /// <summary>Builds a resolver from the project settings; files are probed with <c>ResourceLoader.Exists</c>.</summary>
    public static IVoiceResolver CreateResolver() =>
        ResolverOverride?.Invoke() ?? new ConventionVoiceResolver(path => ResourceLoader.Exists(path), Pattern(), FallbackLocale());

    /// <summary>Loads the audio file at <paramref name="path"/>, or null when it is empty or cannot be loaded.</summary>
    public static AudioStream? Load(string? path) =>
        string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path) ? null : ResourceLoader.Load<AudioStream>(path);
}
