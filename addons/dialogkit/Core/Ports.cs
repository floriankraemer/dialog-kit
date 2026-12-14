using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Core;

// Ports: the game (or the in-memory defaults) implements these. The toolkit depends only on the interfaces.

#region Standing

/// <summary>Raw standing storage. Values are unbounded doubles; the policy and tiers interpret them.</summary>
public interface IStandingStore
{
    double GetCharacter(string playerId, string characterId);
    void SetCharacter(string playerId, string characterId, double value);
    double GetFaction(string playerId, string factionId);
    void SetFaction(string playerId, string factionId, double value);
}

/// <summary>Combines personal and faction standing into the value dialogs check (strategy).</summary>
public interface IStandingPolicy
{
    double Effective(double personal, double? faction);
}

/// <summary>A named band of standing, e.g. "friendly" from 10 upwards.</summary>
public sealed record StandingTier(string Id, double MinValue, LocalizedText Name);

/// <summary>High-level standing operations used by conditions, effects and the AI prompt.</summary>
public interface IStandingService
{
    double GetPersonal(string playerId, string characterId);
    double GetFaction(string playerId, string factionId);
    /// <summary>Personal standing combined with the character's faction standing (if it has a faction).</summary>
    double GetEffective(string playerId, CharacterDef character);
    StandingTier GetTier(double value);
    IReadOnlyList<StandingTier> Tiers { get; }
    void ChangePersonal(string playerId, string characterId, double delta);
    /// <summary>Changes faction standing; with <paramref name="spillover"/> related factions change by delta * relation weight.</summary>
    void ChangeFaction(string playerId, string factionId, double delta, bool spillover = true);
}

#endregion

#region Quests

public enum QuestState { NotStarted, Active, Completed, Failed }

/// <summary>Bridge to the game's quest system. The toolkit never owns quest data.</summary>
public interface IQuestService
{
    QuestState GetState(string playerId, string questId);
    bool IsObjectiveComplete(string playerId, string questId, string objectiveId);
    void Start(string playerId, string questId);
    /// <summary>Marks an objective complete, or advances the quest one step when objectiveId is null.</summary>
    void Advance(string playerId, string questId, string? objectiveId);
    void Complete(string playerId, string questId);
    void Fail(string playerId, string questId);
}

#endregion

#region Variables and history

public enum VariableScope
{
    /// <summary>Shared by everyone. Owner is ignored ("").</summary>
    Global,
    /// <summary>Per player. Owner = player id.</summary>
    Player,
    /// <summary>Per character and player. Owner = "playerId/characterId".</summary>
    Character,
    /// <summary>Per dialog session, initialized from <see cref="DialogGraph.LocalVariables"/>. Owner = session id.</summary>
    Dialog,
}

public readonly record struct VariableKey(VariableScope Scope, string Owner, string Name);

/// <summary>Flags and numbers. Values follow the <see cref="ParamBag"/> value rules.</summary>
public interface IVariableStore
{
    object? Get(VariableKey key);
    void Set(VariableKey key, object? value);
}

/// <summary>Remembers what a player has seen and chosen (for "visited" conditions and once-only options).</summary>
public interface IVisitHistory
{
    int GetVisitCount(string playerId, string graphId, string nodeId);
    void RecordVisit(string playerId, string graphId, string nodeId);
    bool WasOptionChosen(string playerId, string graphId, string optionId);
    void RecordOptionChosen(string playerId, string graphId, string optionId);
}

public interface IRandomSource
{
    /// <summary>Uniform in [0, 1).</summary>
    double NextDouble();
}

#endregion

#region Localization

/// <summary>What a voice lookup is about. TextKey is the localization key; Override the node's explicit voice path, if any.</summary>
public sealed record VoiceRequest(string TextKey, string Locale, string SpeakerId, string GraphId, string NodeId, string? OptionId = null, string? Override = null);

/// <summary>Finds the audio file for a shown text in a locale. Returns null when there is none.</summary>
public interface IVoiceResolver
{
    string? Resolve(VoiceRequest request);
}

public interface ILocalizer
{
    /// <summary>
    /// Translates <paramref name="text"/> into <paramref name="locale"/>; falls back to
    /// <see cref="LocalizedText.Fallback"/> when the key is unknown. Placeholders "{name}" are replaced from args.
    /// </summary>
    string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null);
    bool HasKey(string key, string locale);
}

/// <summary>
/// Adds values for <c>{name}</c> placeholders in dialog text (player name, gold, time of day ...). Runs after the
/// built-in <see cref="DefaultTextArguments"/>, so it may add to or override them.
/// </summary>
public interface ITextArgumentsProvider
{
    void Contribute(DialogContext context, IDictionary<string, object?> args);
}

#endregion

#region Events

/// <summary>Where an event happened.</summary>
public sealed record DialogEventContext(string SessionId, string PlayerId, string? CharacterId, string GraphId, string? NodeId);

public sealed record DialogEvent(string Name, ParamBag Payload, DialogEventContext Context);

/// <summary>Built-in lifecycle event names. Content-defined events use any other name.</summary>
public static class DialogEventNames
{
    public const string Started = "dialog.started";
    public const string NodeEntered = "node.entered";
    public const string LineShown = "line.shown";
    public const string OptionChosen = "option.chosen";
    public const string Ended = "dialog.ended";
    /// <summary>An AI line fell back to its authored text. Payload: node, reason.</summary>
    public const string AiFallback = "ai.fallback";
}

/// <summary>Publish/subscribe hub between the dialog runtime and other game systems (observer).</summary>
public interface IDialogEventBus
{
    void Publish(DialogEvent e);
    /// <summary>Subscribes to events named <paramref name="name"/>, or to all events when null. Dispose to unsubscribe.</summary>
    IDisposable Subscribe(string? name, Action<DialogEvent> handler);
}

#endregion

#region AI

public enum AiRole { User, Assistant }

public sealed record AiMessage(AiRole Role, string Content);

public sealed record AiRequest(string SystemPrompt, IReadOnlyList<AiMessage> Messages)
{
    public int MaxTokens { get; init; } = 300;
    public double? Temperature { get; init; }
    /// <summary>Provider-specific model id; null = provider default.</summary>
    public string? Model { get; init; }
}

public sealed record AiResponse(string Text, string? StopReason = null);

/// <summary>A large language model backend (Claude API, local LLM, mock ...).</summary>
public interface IDialogAiProvider
{
    string Name { get; }
    Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken ct = default);
    IAsyncEnumerable<string> StreamAsync(AiRequest request, CancellationToken ct = default);
}

/// <summary>Produces the text of an <see cref="AiLineNode"/>. The runtime falls back to authored text on failure.</summary>
public interface ILineSynthesizer
{
    Task<string> SynthesizeAsync(AiLineNode node, DialogContext context, CancellationToken ct = default);
}

public sealed record RoleplayRequest(DialogContext Context, string PlayerText, IReadOnlyList<PresentedOption> AvailableOptions);

/// <summary>
/// AI reply in live role-play. <see cref="MatchedOptionId"/> maps the player's free text onto an authored
/// option (or null), so outcomes and events stay authored even when the conversation is improvised.
/// </summary>
public sealed record RoleplayReply(string Text, string? MatchedOptionId);

public interface ICharacterRoleplayer
{
    Task<RoleplayReply> ReplyAsync(RoleplayRequest request, CancellationToken ct = default);
}

#endregion
