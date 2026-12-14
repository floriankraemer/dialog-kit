using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Core;

/// <summary>All services a dialog needs. Built once per game and shared by sessions.</summary>
public sealed record DialogServices
{
    public required IDialogContentProvider Content { get; init; }
    public required IHandlerRegistry Registry { get; init; }
    public required IStandingService Standing { get; init; }
    public required IQuestService Quests { get; init; }
    public required IVariableStore Variables { get; init; }
    public required IVisitHistory Visits { get; init; }
    public required ILocalizer Localizer { get; init; }
    public required IDialogEventBus Events { get; init; }
    public required IRandomSource Random { get; init; }
    /// <summary>Optional. Without it <see cref="AiLineNode"/>s use their fallback text.</summary>
    public ILineSynthesizer? Synthesizer { get; init; }
    /// <summary>Upper bound for one synthesized line before the fallback is used.</summary>
    public TimeSpan AiTimeout { get; init; } = TimeSpan.FromSeconds(15);
    /// <summary>Receives exceptions thrown by event listeners (they never affect the session). Null = <see cref="System.Diagnostics.Trace.TraceError(string)"/>.</summary>
    public Action<Exception>? OnListenerError { get; init; }
    /// <summary>Game-specific placeholder values, applied after <see cref="DefaultTextArguments"/> (later providers win).</summary>
    public IReadOnlyList<ITextArgumentsProvider> TextArguments { get; init; } = Array.Empty<ITextArgumentsProvider>();
    /// <summary>Optional. Finds the audio file for a shown text. Null = steps carry no voice paths.</summary>
    public IVoiceResolver? Voice { get; init; }
}

/// <summary>Everything a handler may look at while a dialog runs.</summary>
public sealed record DialogContext
{
    public required string SessionId { get; init; }
    public required string PlayerId { get; init; }
    public required DialogGraph Graph { get; init; }
    /// <summary>The character spoken to, or null for graphs without a character.</summary>
    public CharacterDef? Character { get; init; }
    public string? NodeId { get; init; }
    public required string Locale { get; init; }
    public required DialogServices Services { get; init; }
    /// <summary>Lines and choices so far (oldest first).</summary>
    public IReadOnlyList<TranscriptEntry> Transcript { get; init; } = Array.Empty<TranscriptEntry>();

    public DialogEventContext EventContext => new(SessionId, PlayerId, Character?.Id, Graph.Id, NodeId);
}

/// <summary>One entry in the conversation log. SpeakerId is a character id or one of <see cref="Speakers"/>.</summary>
public sealed record TranscriptEntry(string SpeakerId, string Text, string NodeId, string? OptionId = null);

/// <summary>What the UI must show now.</summary>
public abstract record DialogStep(string? NodeId);

/// <summary>A line to display; call Advance to continue. VoicePath is the resolved audio file, or null (no resolver, no file, AI text).</summary>
public sealed record LineStep(string NodeId, string SpeakerId, string Text, bool IsAiGenerated, string? VoicePath = null) : DialogStep(NodeId);

/// <summary>An option as shown. VoicePath is the resolved audio file of its text, or null.</summary>
public sealed record PresentedOption(string Id, string Text, bool Enabled, string? DisabledReason, string? VoicePath = null);

/// <summary>Options to pick from; call Choose with an enabled option id. PromptVoicePath is the prompt's audio file, or null.</summary>
public sealed record ChoiceStep(string NodeId, string? Prompt, IReadOnlyList<PresentedOption> Options, string? PromptVoicePath = null) : DialogStep(NodeId);

/// <summary>The dialog is over.</summary>
public sealed record EndStep(string? NodeId, string? Outcome) : DialogStep(NodeId);

/// <summary>
/// Serializable state of a session, for save games and host-authoritative networking.
/// CurrentGeneratedText holds the current step text if it was AI-generated, so a restore shows the same line.
/// Outcome is the end outcome of a finished session (NodeId is null then).
/// </summary>
public sealed record DialogSnapshot(
    string SessionId,
    string PlayerId,
    string GraphId,
    string? CharacterId,
    string? NodeId,
    string Locale,
    IReadOnlyList<TranscriptEntry> Transcript,
    string? CurrentGeneratedText = null,
    string? Outcome = null);

/// <summary>A running conversation. Not thread-safe; drive it from one thread.</summary>
public interface IDialogSession
{
    string SessionId { get; }
    string PlayerId { get; }
    DialogContext Context { get; }
    /// <summary>Null before start.</summary>
    DialogStep? Current { get; }
    bool IsFinished { get; }
    IReadOnlyList<TranscriptEntry> Transcript { get; }

    /// <summary>Enters the entry node (or <paramref name="nodeId"/>) and runs to the first Line, Choice or End.</summary>
    Task<DialogStep> StartAsync(string? nodeId = null, CancellationToken ct = default);
    /// <summary>Continues after a <see cref="LineStep"/>. Throws <see cref="InvalidOperationException"/> on other steps.</summary>
    Task<DialogStep> AdvanceAsync(CancellationToken ct = default);
    /// <summary>Chooses an enabled option of the current <see cref="ChoiceStep"/>. Throws on invalid ids.</summary>
    Task<DialogStep> ChooseAsync(string optionId, CancellationToken ct = default);
    /// <summary>
    /// Re-renders the current step against the current game state (conditions, placeholders, voice) without
    /// running effects, publishing events, recording visits or calling the AI. Use it after an external event changed
    /// state while a step is shown. Returns the new current step; an <see cref="EndStep"/> is returned unchanged.
    /// Throws <see cref="InvalidOperationException"/> before start.
    /// </summary>
    DialogStep Refresh();
    DialogSnapshot Snapshot();
}

/// <summary>Creates and restores sessions (factory).</summary>
public interface IDialogEngine
{
    DialogServices Services { get; }
    /// <summary>Creates a session for <paramref name="graphId"/>; the character defaults to the graph's character.</summary>
    IDialogSession CreateSession(string playerId, string graphId, string locale, string? characterId = null);
    /// <summary>Starts the character's default dialog. Throws when the character has none.</summary>
    IDialogSession CreateSessionForCharacter(string playerId, string characterId, string locale);
    IDialogSession Restore(DialogSnapshot snapshot);
}
