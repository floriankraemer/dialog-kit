using System.Collections.Generic;

namespace DialogKit.Core;

public enum IssueSeverity { Info, Warning, Error }

/// <summary>A problem found in authored content. Code is a stable id such as "dangling_target".</summary>
public sealed record ValidationIssue(IssueSeverity Severity, string Code, string Message)
{
    public string? GraphId { get; init; }
    public string? NodeId { get; init; }
    public string? OptionId { get; init; }
    public string? CharacterId { get; init; }
    public string? FactionId { get; init; }
}

public sealed record ValidationOptions
{
    /// <summary>When non-empty, missing translations for these locales are reported as warnings.</summary>
    public IReadOnlyList<string> Locales { get; init; } = System.Array.Empty<string>();
    public ILocalizer? Localizer { get; init; }
}

/// <summary>Static checks over content (dangling targets, unreachable nodes, unknown handler types ...).</summary>
public interface IDialogValidator
{
    IReadOnlyList<ValidationIssue> ValidateGraph(DialogGraph graph, IDialogContentProvider content, IHandlerRegistry registry, ValidationOptions? options = null);
    IReadOnlyList<ValidationIssue> ValidateAll(IDialogContentProvider content, IHandlerRegistry registry, ValidationOptions? options = null);
}
