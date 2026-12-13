using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>Settings for <see cref="OllamaProvider"/> (local LLM server).</summary>
public sealed class OllamaOptions
{
    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "llama3.2";
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(120);

    /// <summary>Reads DIALOGKIT_OLLAMA_URL and DIALOGKIT_OLLAMA_MODEL.</summary>
    public static OllamaOptions FromEnvironment(Func<string, string?>? getEnv = null)
    {
        getEnv ??= Environment.GetEnvironmentVariable;
        var o = new OllamaOptions();
        var url = getEnv("DIALOGKIT_OLLAMA_URL");
        if (!string.IsNullOrWhiteSpace(url)) o.BaseUrl = url.Trim();
        var model = getEnv("DIALOGKIT_OLLAMA_MODEL");
        if (!string.IsNullOrWhiteSpace(model)) o.Model = model.Trim();
        return o;
    }
}

/// <summary>Ollama's /api/chat endpoint. Complete is non-streaming, Stream reads NDJSON.</summary>
public sealed class OllamaProvider : IDialogAiProvider
{
    private readonly OllamaOptions _options;
    private readonly HttpClient _http;

    public OllamaProvider(OllamaOptions options, HttpClient? http = null)
    {
        _options = options;
        _http = http ?? new HttpClient();
    }

    public string Name => "ollama";

    public async Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken ct = default)
    {
        using var message = BuildMessage(request, stream: false);
        using var response = await AiHttp.SendAsync(_http, message, _options.Timeout, false, "Ollama", null, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(body);
            var text = ContentOf(doc.RootElement) ?? "";
            var stop = doc.RootElement.TryGetProperty("done_reason", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            return new AiResponse(text, stop);
        }
        catch (JsonException ex)
        {
            throw new DialogAiException("Ollama returned an unreadable response.", ex);
        }
    }

    public async IAsyncEnumerable<string> StreamAsync(AiRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var message = BuildMessage(request, stream: true);
        var response = await AiHttp.SendAsync(_http, message, _options.Timeout, true, "Ollama", null, ct).ConfigureAwait(false);
        await foreach (var line in AiHttp.ReadLinesAsync(response, _options.Timeout, ct).ConfigureAwait(false))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var (text, done) = ParseLine(line);
            if (!string.IsNullOrEmpty(text)) yield return text;
            if (done) yield break;
        }
    }

    private static (string? Text, bool Done) ParseLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String)
                throw new DialogAiException("Ollama stream error: " + err.GetString());
            var done = doc.RootElement.TryGetProperty("done", out var d) && d.ValueKind == JsonValueKind.True;
            return (ContentOf(doc.RootElement), done);
        }
        catch (JsonException)
        {
            return (null, false);
        }
    }

    private static string? ContentOf(JsonElement root) =>
        root.TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String
            ? c.GetString() : null;

    private HttpRequestMessage BuildMessage(AiRequest request, bool stream)
    {
        var body = AiHttp.WriteJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("model", request.Model ?? _options.Model);
            w.WriteBoolean("stream", stream);
            w.WriteStartArray("messages");
            if (!string.IsNullOrEmpty(request.SystemPrompt))
            {
                w.WriteStartObject();
                w.WriteString("role", "system");
                w.WriteString("content", request.SystemPrompt);
                w.WriteEndObject();
            }
            foreach (var m in request.Messages)
            {
                w.WriteStartObject();
                w.WriteString("role", m.Role == AiRole.Assistant ? "assistant" : "user");
                w.WriteString("content", m.Content);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartObject("options");
            w.WriteNumber("num_predict", request.MaxTokens);
            if (request.Temperature is { } temp) w.WriteNumber("temperature", temp);
            w.WriteEndObject();
            w.WriteEndObject();
        });
        return AiHttp.JsonPost(_options.BaseUrl.TrimEnd('/') + "/api/chat", body);
    }
}
