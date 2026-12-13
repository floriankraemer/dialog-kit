using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>Settings for <see cref="AnthropicProvider"/>. The API key is never included in <see cref="ToString"/>.</summary>
public sealed class AnthropicOptions
{
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "claude-sonnet-5-5";
    public string BaseUrl { get; set; } = "https://api.anthropic.com";
    public string ApiVersion { get; set; } = "2023-06-01";
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Reads ANTHROPIC_API_KEY and optionally DIALOGKIT_ANTHROPIC_MODEL.</summary>
    public static AnthropicOptions FromEnvironment(Func<string, string?>? getEnv = null)
    {
        getEnv ??= Environment.GetEnvironmentVariable;
        var o = new AnthropicOptions();
        var key = getEnv("ANTHROPIC_API_KEY");
        if (!string.IsNullOrWhiteSpace(key)) o.ApiKey = key.Trim();
        var model = getEnv("DIALOGKIT_ANTHROPIC_MODEL");
        if (!string.IsNullOrWhiteSpace(model)) o.Model = model.Trim();
        return o;
    }

    public override string ToString() => $"AnthropicOptions {{ Model = {Model}, BaseUrl = {BaseUrl}, ApiKey = {(string.IsNullOrEmpty(ApiKey) ? "unset" : "***")} }}";
}

/// <summary>
/// Claude via the Messages API over plain HTTP. Temperature is only sent when the request sets it
/// (some current models reject non-default sampling values).
/// </summary>
public sealed class AnthropicProvider : IDialogAiProvider
{
    private readonly AnthropicOptions _options;
    private readonly HttpClient _http;

    public AnthropicProvider(AnthropicOptions options, HttpClient? http = null)
    {
        _options = options;
        _http = http ?? new HttpClient();
    }

    public string Name => "anthropic";

    public async Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken ct = default)
    {
        using var message = BuildMessage(request, stream: false);
        using var response = await AiHttp.SendAsync(_http, message, _options.Timeout, false, "Anthropic", _options.ApiKey, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(body);
            var sb = new StringBuilder();
            if (doc.RootElement.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                foreach (var block in content.EnumerateArray())
                    if (block.TryGetProperty("type", out var t) && t.GetString() == "text" && block.TryGetProperty("text", out var text))
                        sb.Append(text.GetString());
            var stop = doc.RootElement.TryGetProperty("stop_reason", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            return new AiResponse(sb.ToString(), stop);
        }
        catch (JsonException ex)
        {
            throw new DialogAiException("Anthropic returned an unreadable response.", ex);
        }
    }

    public async IAsyncEnumerable<string> StreamAsync(AiRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var message = BuildMessage(request, stream: true);
        var response = await AiHttp.SendAsync(_http, message, _options.Timeout, true, "Anthropic", _options.ApiKey, ct).ConfigureAwait(false);
        await foreach (var line in AiHttp.ReadLinesAsync(response, _options.Timeout, ct).ConfigureAwait(false))
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var evt = ParseEvent(line[5..].Trim(), _options.ApiKey);
            if (evt.Done) yield break;
            if (evt.Text != null) yield return evt.Text;
        }
    }

    private readonly record struct StreamEvent(string? Text, bool Done);

    private static StreamEvent ParseEvent(string json, string? key)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
            switch (type)
            {
                case "content_block_delta":
                    if (root.TryGetProperty("delta", out var d) && d.TryGetProperty("type", out var dt) && dt.GetString() == "text_delta"
                        && d.TryGetProperty("text", out var text))
                        return new StreamEvent(text.GetString(), false);
                    return default;
                case "message_stop":
                    return new StreamEvent(null, true);
                case "error":
                    throw new DialogAiException("Anthropic stream error: " + AiHttp.Scrub(AiHttp.ExtractErrorMessage(json), key));
                default:
                    return default;
            }
        }
        catch (JsonException)
        {
            return default; // ignore malformed keep-alive style lines
        }
    }

    private HttpRequestMessage BuildMessage(AiRequest request, bool stream)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            throw new DialogAiException("Anthropic API key is not configured (set ANTHROPIC_API_KEY or AnthropicOptions.ApiKey).");

        var body = AiHttp.WriteJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("model", request.Model ?? _options.Model);
            w.WriteNumber("max_tokens", request.MaxTokens);
            if (!string.IsNullOrEmpty(request.SystemPrompt)) w.WriteString("system", request.SystemPrompt);
            w.WriteStartArray("messages");
            foreach (var m in request.Messages)
            {
                w.WriteStartObject();
                w.WriteString("role", m.Role == AiRole.Assistant ? "assistant" : "user");
                w.WriteString("content", m.Content);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (request.Temperature is { } temp) w.WriteNumber("temperature", temp);
            if (stream) w.WriteBoolean("stream", true);
            w.WriteEndObject();
        });

        var message = AiHttp.JsonPost(_options.BaseUrl.TrimEnd('/') + "/v1/messages", body);
        message.Headers.TryAddWithoutValidation("x-api-key", _options.ApiKey);
        message.Headers.TryAddWithoutValidation("anthropic-version", _options.ApiVersion);
        return message;
    }
}
