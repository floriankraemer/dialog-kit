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

public class OllamaProviderTests
{
    private static AiRequest Req() => new("Be Anna.", new[] { new AiMessage(AiRole.User, "Hi"), new AiMessage(AiRole.Assistant, "Yo") })
        { MaxTokens = 80, Temperature = 0.3 };

    [Fact]
    public async Task CompleteSendsSystemFirstNonStreamingAndParses()
    {
        var h = new FakeHandler(HttpStatusCode.OK,
            "{\"model\":\"llama3.2\",\"message\":{\"role\":\"assistant\",\"content\":\"Greetings.\"},\"done\":true,\"done_reason\":\"stop\"}");
        var p = new OllamaProvider(new OllamaOptions(), h.Client());

        var res = await p.CompleteAsync(Req());

        Assert.Equal("Greetings.", res.Text);
        Assert.Equal("stop", res.StopReason);
        Assert.Equal("http://localhost:11434/api/chat", h.Last.Uri!.ToString());
        Assert.Equal(
            "{\"model\":\"llama3.2\",\"stream\":false,\"messages\":[{\"role\":\"system\",\"content\":\"Be Anna.\"}," +
            "{\"role\":\"user\",\"content\":\"Hi\"},{\"role\":\"assistant\",\"content\":\"Yo\"}]," +
            "\"options\":{\"num_predict\":80,\"temperature\":0.3}}",
            h.Last.Body);
        Assert.Equal("ollama", p.Name);
    }

    [Fact]
    public async Task StreamParsesNdjson()
    {
        const string nd =
            "{\"message\":{\"role\":\"assistant\",\"content\":\"Hel\"},\"done\":false}\n" +
            "{\"message\":{\"role\":\"assistant\",\"content\":\"lo\"},\"done\":false}\n" +
            "{\"message\":{\"role\":\"assistant\",\"content\":\"\"},\"done\":true,\"done_reason\":\"stop\"}\n";
        var h = new FakeHandler(HttpStatusCode.OK, nd, "application/x-ndjson");
        var p = new OllamaProvider(new OllamaOptions { Model = "qwen", BaseUrl = "http://box:1234/" }, h.Client());

        var parts = new List<string>();
        await foreach (var t in p.StreamAsync(Req() with { Model = null })) parts.Add(t);

        Assert.Equal(new[] { "Hel", "lo" }, parts);
        Assert.Equal("http://box:1234/api/chat", h.Last.Uri!.ToString());
        using var doc = JsonDocument.Parse(h.Last.Body);
        Assert.True(doc.RootElement.GetProperty("stream").GetBoolean());
        Assert.Equal("qwen", doc.RootElement.GetProperty("model").GetString());
    }

    [Fact]
    public async Task ErrorMapsToDialogAiException()
    {
        var h = new FakeHandler(HttpStatusCode.NotFound, "{\"error\":\"model 'x' not found\"}");
        var p = new OllamaProvider(new OllamaOptions(), h.Client());
        var ex = await Assert.ThrowsAsync<DialogAiException>(() => p.CompleteAsync(Req()));
        Assert.Equal(404, ex.StatusCode);
        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public void OptionsFromEnvironment()
    {
        var env = new Dictionary<string, string> { ["DIALOGKIT_OLLAMA_URL"] = "http://h:1", ["DIALOGKIT_OLLAMA_MODEL"] = "m" };
        var o = OllamaOptions.FromEnvironment(k => env.GetValueOrDefault(k));
        Assert.Equal("http://h:1", o.BaseUrl);
        Assert.Equal("m", o.Model);
        var d = OllamaOptions.FromEnvironment(_ => null);
        Assert.Equal("http://localhost:11434", d.BaseUrl);
        Assert.Equal("llama3.2", d.Model);
    }

    private sealed class StallingContent : System.Net.Http.HttpContent
    {
        protected override Task SerializeToStreamAsync(System.IO.Stream stream, System.Net.TransportContext? context) => Task.CompletedTask;
        protected override bool TryComputeLength(out long length) { length = -1; return false; }
        protected override Task<System.IO.Stream> CreateContentReadStreamAsync() => Task.FromResult<System.IO.Stream>(new StallStream());
    }

    private sealed class StallStream : System.IO.Stream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, System.Threading.CancellationToken ct = default)
        {
            await Task.Delay(System.Threading.Timeout.Infinite, ct);
            return 0;
        }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, System.IO.SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    [Fact]
    public async Task StreamThatStallsAfterHeadersTimesOut()
    {
        var h = new FakeHandler(() => new System.Net.Http.HttpResponseMessage(HttpStatusCode.OK) { Content = new StallingContent() });
        var p = new OllamaProvider(new OllamaOptions { Model = "qwen", Timeout = TimeSpan.FromMilliseconds(150) }, h.Client());
        var e = await Assert.ThrowsAsync<DialogAiException>(async () =>
        {
            await foreach (var _ in p.StreamAsync(Req())) { }
        });
        Assert.Contains("timed out", e.Message);
    }
}
