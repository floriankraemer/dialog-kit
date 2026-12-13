using System;
using System.Net.Http;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>Creates the provider named by DIALOGKIT_AI_PROVIDER (anthropic | ollama | mock | none).</summary>
public static class AiProviderFactory
{
    public const string ProviderVariable = "DIALOGKIT_AI_PROVIDER";

    /// <summary>Returns null for "none", unset or unknown names, and for anthropic without an API key.</summary>
    public static IDialogAiProvider? FromEnvironment(HttpClient? http = null) => Create(Environment.GetEnvironmentVariable, http);

    /// <summary>Same as <see cref="FromEnvironment"/> with an injectable environment lookup.</summary>
    public static IDialogAiProvider? Create(Func<string, string?> getEnv, HttpClient? http = null)
    {
        switch (getEnv(ProviderVariable)?.Trim().ToLowerInvariant())
        {
            case "anthropic":
                var options = AnthropicOptions.FromEnvironment(getEnv);
                return string.IsNullOrEmpty(options.ApiKey) ? null : new AnthropicProvider(options, http);
            case "ollama":
                return new OllamaProvider(OllamaOptions.FromEnvironment(getEnv), http);
            case "mock":
                return new MockAiProvider(_ => "This is a mock reply.");
            default:
                return null;
        }
    }
}
