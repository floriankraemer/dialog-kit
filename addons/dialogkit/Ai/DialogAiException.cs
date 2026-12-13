using System;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>An AI backend failed (network, HTTP error, timeout, empty answer). The runtime then uses the authored fallback.</summary>
public sealed class DialogAiException : DialogException
{
    /// <summary>HTTP status code when the failure came from an HTTP response; otherwise null.</summary>
    public int? StatusCode { get; }

    public DialogAiException(string message, int? statusCode = null) : base(message) => StatusCode = statusCode;

    public DialogAiException(string message, Exception inner, int? statusCode = null) : base(message, inner) => StatusCode = statusCode;
}
