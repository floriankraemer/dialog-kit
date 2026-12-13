namespace DialogKit.Core;

/// <summary>What a node executor decided. The session loop interprets it.</summary>
internal abstract record NodeOutcome;

/// <summary>A user-facing step. <see cref="GeneratedText"/> is set for AI lines that succeeded.</summary>
internal sealed record ShowStep(DialogStep Step, string? GeneratedText = null) : NodeOutcome;

/// <summary>Continue in the same graph at <see cref="NodeId"/>; null ends the dialog.</summary>
internal sealed record GoTo(string? NodeId) : NodeOutcome;

/// <summary>Continue in another graph (null = same) at a node (null = entry).</summary>
internal sealed record JumpTo(string? GraphId, string? NodeId) : NodeOutcome;

/// <summary>End the dialog.</summary>
internal sealed record FinishDialog(string? Outcome) : NodeOutcome;
