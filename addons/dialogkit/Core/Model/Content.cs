using System;
using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>A translatable text: a localization key plus the authored fallback (source language) text.</summary>
public sealed record LocalizedText(string Key, string Fallback = "")
{
    public static readonly LocalizedText Empty = new("", "");
    public bool IsEmpty => Key.Length == 0 && Fallback.Length == 0;
}

/// <summary>
/// Free-text description of a character used to brief an AI: it becomes the system prompt for
/// synthesized lines and live role-play. All fields are optional authoring prose.
/// </summary>
public sealed record Persona
{
    public static readonly Persona Empty = new();

    public string Description { get; init; } = "";
    public string Personality { get; init; } = "";
    public string SpeechStyle { get; init; } = "";
    public string Knowledge { get; init; } = "";
    public string Secrets { get; init; } = "";
    public string Goals { get; init; } = "";
    /// <summary>Things the character never says or does (content and lore limits for the AI).</summary>
    public string Boundaries { get; init; } = "";
    public IReadOnlyList<string> ExampleLines { get; init; } = Array.Empty<string>();

    public bool IsEmpty => this == Empty || (Description + Personality + SpeechStyle + Knowledge + Secrets + Goals + Boundaries).Length == 0 && ExampleLines.Count == 0;
}

/// <summary>A non-player character that can be talked to. A faction is optional.</summary>
public sealed record CharacterDef
{
    public required string Id { get; init; }
    public LocalizedText Name { get; init; } = LocalizedText.Empty;
    /// <summary>Faction this character belongs to, or null when unaffiliated.</summary>
    public string? FactionId { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    /// <summary>Dialog started when the player talks to the character without a specific graph.</summary>
    public string? DefaultDialogId { get; init; }
    public Persona Persona { get; init; } = Persona.Empty;
    /// <summary>Game-specific data the toolkit does not interpret (portrait path, voice id, ...).</summary>
    public ParamBag Attributes { get; init; } = ParamBag.Empty;
}

/// <summary>A group characters can belong to. Standing with a faction affects all its members.</summary>
public sealed record FactionDef
{
    public required string Id { get; init; }
    public LocalizedText Name { get; init; } = LocalizedText.Empty;
    /// <summary>
    /// Other faction id to weight in [-1, 1]. A standing change with this faction spills over to related
    /// factions multiplied by the weight (allies positive, rivals negative).
    /// </summary>
    public IReadOnlyDictionary<string, double> Relations { get; init; } = new Dictionary<string, double>();
    public ParamBag Attributes { get; init; } = ParamBag.Empty;
}

/// <summary>Read access to all authored content. Implemented by the serialization layer's database.</summary>
public interface IDialogContentProvider
{
    CharacterDef? GetCharacter(string id);
    FactionDef? GetFaction(string id);
    DialogGraph? GetGraph(string id);
    IEnumerable<CharacterDef> Characters { get; }
    IEnumerable<FactionDef> Factions { get; }
    IEnumerable<DialogGraph> Graphs { get; }
}
