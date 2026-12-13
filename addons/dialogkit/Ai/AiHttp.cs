using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Ai;

/// <summary>Shared HTTP plumbing for the providers: timeouts, error mapping, secret scrubbing, line streaming.</summary>
internal static class AiHttp
{
    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string WriteJson(Action<Utf8JsonWriter> write)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, WriterOptions)) write(w);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static HttpRequestMessage JsonPost(string url, string body) =>
        new(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>
    /// Sends the request. Throws <see cref="DialogAiException"/> for transport failures, timeouts and non-success
    /// status codes. <paramref name="secret"/> is removed from every message that leaves this method.
    /// </summary>
    public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage request, TimeSpan timeout,
        bool streaming, string provider, string? secret, CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request,
                streaming ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead,
                timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new DialogAiException($"{provider} request timed out after {timeout.TotalSeconds:0.#}s.");
        }
        catch (HttpRequestException ex)
        {
            throw new DialogAiException($"{provider} request failed: {Scrub(ex.Message, secret)}", ex);
        }

        if (response.IsSuccessStatusCode) return response;

        var status = (int)response.StatusCode;
        string body;
        try { body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException) { body = ""; }
        response.Dispose();
        var detail = ExtractErrorMessage(body);
        throw new DialogAiException($"{provider} API error {status}: {Scrub(detail, secret)}", status);
    }

    /// <summary>
    /// Streams the response body line by line. Every read must finish within <paramref name="idleTimeout"/>
    /// (a stalled stream throws <see cref="DialogAiException"/>).
    /// </summary>
    public static async IAsyncEnumerable<string> ReadLinesAsync(HttpResponseMessage response, TimeSpan idleTimeout, [EnumeratorCancellation] CancellationToken ct)
    {
        using (response)
        {
            using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (true)
            {
                string? line;
                using (var idle = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    idle.CancelAfter(idleTimeout);
                    try
                    {
                        line = await reader.ReadLineAsync(idle.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new DialogAiException($"The AI response timed out: no data for {idleTimeout.TotalSeconds:0.#}s.");
                    }
                }
                if (line == null) yield break;
                yield return line;
            }
        }
    }

    public static string Scrub(string text, string? secret) =>
        string.IsNullOrEmpty(secret) ? text : text.Replace(secret, "[redacted]", StringComparison.Ordinal);

    /// <summary>Pulls a readable message out of {"error":{"message":..}} / {"error":".."} bodies; falls back to a trimmed body.</summary>
    internal static string ExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.String) return err.GetString() ?? "";
                if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                    return m.GetString() ?? "";
            }
        }
        catch (JsonException) { }
        var t = body.Trim();
        return t.Length == 0 ? "(no error details)" : t.Length > 300 ? t[..300] : t;
    }
}
