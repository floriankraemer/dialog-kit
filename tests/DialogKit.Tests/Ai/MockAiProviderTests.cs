using System.Collections.Generic;
using System.Threading.Tasks;
using DialogKit.Ai;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Ai;

public class MockAiProviderTests
{
    private static AiRequest Req(string text = "hi") => new("sys", new[] { new AiMessage(AiRole.User, text) });

    [Fact]
    public async Task ReturnsScriptedResponsesInOrderAndRecordsRequests()
    {
        var m = new MockAiProvider("one", "two");
        Assert.Equal("one", (await m.CompleteAsync(Req("a"))).Text);
        Assert.Equal("two", (await m.CompleteAsync(Req("b"))).Text);
        Assert.Equal(2, m.Requests.Count);
        Assert.Equal("b", m.Requests[1].Messages[0].Content);
        await Assert.ThrowsAsync<DialogAiException>(() => m.CompleteAsync(Req()));
    }

    [Fact]
    public async Task FuncResponderSeesRequest()
    {
        var m = new MockAiProvider(r => "echo:" + r.Messages[0].Content);
        Assert.Equal("echo:yo", (await m.CompleteAsync(Req("yo"))).Text);
    }

    [Fact]
    public async Task StreamSplitsIntoWordsThatConcatenateToTheText()
    {
        var m = new MockAiProvider("Hello big  world");
        var parts = new List<string>();
        await foreach (var p in m.StreamAsync(Req())) parts.Add(p);
        Assert.Equal(new[] { "Hello ", "big  ", "world" }, parts);
        Assert.Equal("mock", m.Name);
    }
}
