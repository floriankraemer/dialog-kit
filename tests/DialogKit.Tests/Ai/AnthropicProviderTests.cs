using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.Tests.Ai.Fakes;
using Xunit;

namespace DialogKit.Tests.Ai;

public class AnthropicProviderTests
{
    private const string Key = "sk-ant-SECRET-123";

    private static AiRequest Req() => new("You are Anna.", new[]
    {
        new AiMessage(AiRole.User, "Hello"),
        new AiMessage(AiRole.Assistant, "Welcome"),
        new AiMessage(AiRole.User, "Ale?"),
    }) { MaxTokens = 150 };

    private static AnthropicProvider Provider(FakeHandler h, Action<AnthropicOptions>? tweak = null)
    {
        var o = new AnthropicOptions { ApiKey = Key };
        tweak?.Invoke(o);
        return new AnthropicProvider(o, h.Client());
    }

    [Fact]
    public async Task CompleteSendsExactRequestAndParsesResponse()
    {
        var h = new FakeHandler(HttpStatusCode.OK,
            "{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"Coming \"},{\"type\":\"text\",\"text\":\"up.\"}],\"stop_reason\":\"end_turn\",\"usage\":{}}");
        var res = await Provider(h).CompleteAsync(Req());

        Assert.Equal("Coming up.", res.Text);
        Assert.Equal("end_turn", res.StopReason);
        var sent = h.Last;
        Assert.Equal(System.Net.Http.HttpMethod.Post, sent.Method);
        Assert.Equal("https://api.anthropic.com/v1/messages", sent.Uri!.ToString());
        Assert.Equal(Key, sent.Headers["x-api-key"]);
        Assert.Equal("2023-06-01", sent.Headers["anthropic-version"]);
        Assert.StartsWith("application/json", sent.Headers["Content-Type"]);
        Assert.Equal(
            "{\"model\":\"claude-sonnet-5-5\",\"max_tokens\":150,\"system\":\"You are Anna.\",\"messages\":[" +
            "{\"role\":\"user\",\"content\":\"Hello\"},{\"role\":\"assistant\",\"content\":\"Welcome\"},{\"role\":\"user\",\"content\":\"Ale?\"}]}",
            sent.Body);
    }

    [Fact]
    public async Task RequestModelTemperatureAndBaseUrlOverrides()
    {
        var h = new FakeHandler(HttpStatusCode.OK, "{\"content\":[{\"type\":\"text\",\"text\":\"x\"}]}");
        var p = Provider(h, o => o.BaseUrl = "https://proxy.example/");
        await p.CompleteAsync(Req() with { Model = "claude-haiku-5-5", Temperature = 0.7 });
        Assert.Equal("https://proxy.example/v1/messages", h.Last.Uri!.ToString());
        using var doc = JsonDocument.Parse(h.Last.Body);
        Assert.Equal("claude-haiku-5-5", doc.RootElement.GetProperty("model").GetString());
        Assert.Equal(0.7, doc.RootElement.GetProperty("temperature").GetDouble());
    }

    [Fact]
    public async Task StreamParsesSseTextDeltas()
    {
        const string sse =
            "event: message_start\ndata: {\"type\":\"message_start\",\"message\":{\"id\":\"m\"}}\n\n" +
            "event: content_block_start\ndata: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}\n\n" +
            "event: ping\ndata: {\"type\":\"ping\"}\n\n" +
            "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"Hel\"}}\n\n" +
            "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"lo\"}}\n\n" +
            "event: content_block_stop\ndata: {\"type\":\"content_block_stop\",\"index\":0}\n\n" +
            "event: message_delta\ndata: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\"}}\n\n" +
            "event: message_stop\ndata: {\"type\":\"message_stop\"}\n\n";
        var h = new FakeHandler(HttpStatusCode.OK, sse, "text/event-stream");

        var parts = new List<string>();
        await foreach (var t in Provider(h).StreamAsync(Req())) parts.Add(t);

        Assert.Equal(new[] { "Hel", "lo" }, parts);
        using var doc = JsonDocument.Parse(h.Last.Body);
        Assert.True(doc.RootElement.GetProperty("stream").GetBoolean());
        Assert.Equal(Key, h.Last.Headers["x-api-key"]);
    }

    [Fact]
    public async Task StreamErrorEventThrows()
    {
        const string sse = "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}\n\n";
        var h = new FakeHandler(HttpStatusCode.OK, sse, "text/event-stream");
        var ex = await Assert.ThrowsAsync<DialogAiException>(async () =>
        {
            await foreach (var _ in Provider(h).StreamAsync(Req())) { }
        });
        Assert.Contains("Overloaded", ex.Message);
    }

    [Fact]
    public async Task ErrorResponseMapsToDialogAiExceptionWithoutKey()
    {
        var h = new FakeHandler(HttpStatusCode.TooManyRequests,
            "{\"type\":\"error\",\"error\":{\"type\":\"rate_limit_error\",\"message\":\"Slow down for key " + Key + "\"}}");
        var ex = await Assert.ThrowsAsync<DialogAiException>(() => Provider(h).CompleteAsync(Req()));
        Assert.Equal(429, ex.StatusCode);
        Assert.Contains("429", ex.Message);
        Assert.Contains("Slow down", ex.Message);
        Assert.DoesNotContain(Key, ex.ToString());
    }

    [Fact]
    public async Task NonJsonErrorBodyStillMapsAndStreamErrorsToo()
    {
        var h = new FakeHandler(HttpStatusCode.BadGateway, "<html>bad gateway</html>", "text/html");
        var ex = await Assert.ThrowsAsync<DialogAiException>(async () =>
        {
            await foreach (var _ in Provider(h).StreamAsync(Req())) { }
        });
        Assert.Equal(502, ex.StatusCode);
        Assert.DoesNotContain(Key, ex.ToString());
    }

    [Fact]
    public async Task MissingKeyThrowsWithoutCallingNetwork()
    {
        var h = new FakeHandler(HttpStatusCode.OK, "{}");
        var p = new AnthropicProvider(new AnthropicOptions(), h.Client());
        await Assert.ThrowsAsync<DialogAiException>(() => p.CompleteAsync(Req()));
        Assert.Empty(h.Sent);
    }

    [Fact]
    public void OptionsNeverPrintTheKeyAndReadEnvironment()
    {
        Assert.DoesNotContain(Key, new AnthropicOptions { ApiKey = Key }.ToString());
        var env = new Dictionary<string, string> { ["ANTHROPIC_API_KEY"] = Key, ["DIALOGKIT_ANTHROPIC_MODEL"] = "claude-opus-5-5" };
        var o = AnthropicOptions.FromEnvironment(k => env.GetValueOrDefault(k));
        Assert.Equal(Key, o.ApiKey);
        Assert.Equal("claude-opus-5-5", o.Model);
        var d = AnthropicOptions.FromEnvironment(_ => null);
        Assert.Null(d.ApiKey);
        Assert.Equal("claude-sonnet-5-5", d.Model);
        Assert.Equal("https://api.anthropic.com", d.BaseUrl);
        Assert.Equal("2023-06-01", d.ApiVersion);
    }

    [Fact]
    public async Task TimeoutMapsToDialogAiException()
    {
        var h = new FakeHandler(HttpStatusCode.OK, "{}");
        var slow = new SlowHandler();
        var p = new AnthropicProvider(new AnthropicOptions { ApiKey = Key, Timeout = TimeSpan.FromMilliseconds(50) }, new System.Net.Http.HttpClient(slow));
        var ex = await Assert.ThrowsAsync<DialogAiException>(() => p.CompleteAsync(Req()));
        Assert.Contains("timed out", ex.Message);
    }

    private sealed class SlowHandler : System.Net.Http.HttpMessageHandler
    {
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage r, System.Threading.CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new System.Net.Http.HttpResponseMessage();
        }
    }
}
