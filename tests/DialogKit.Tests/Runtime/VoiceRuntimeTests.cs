using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class VoiceRuntimeTests
{
    private sealed class FakeVoice : IVoiceResolver
    {
        public List<VoiceRequest> Requests { get; } = new();
        public string? Resolve(VoiceRequest r)
        {
            Requests.Add(r);
            return r.Override ?? (r.TextKey.Length == 0 ? null : $"v/{r.Locale}/{r.SpeakerId}/{r.NodeId}/{r.OptionId}/{r.TextKey}");
        }
    }

    private static DialogGraph G() => Graph("main", "l", "mira",
        Line("l", "Hi", "ai") with { Text = T("Hi", "k.l") },
        new AiLineNode { Id = "ai", Fallback = T("fb", "k.ai"), Voice = "res://x/{locale}/ai", Next = "c" },
        new ChoiceNode
        {
            Id = "c", Prompt = T("Well?", "k.p"), PromptVoice = "res://x/prompt", Options = new[]
            {
                new DialogOption { Id = "a", Text = T("A", "k.a"), Voice = "res://x/a", Target = null },
                new DialogOption { Id = "b", Text = T("B", "k.b"), Target = null },
                new DialogOption { Id = "nokey", Text = T("N"), Target = null },
            },
        });

    private static RuntimeFixture Make(FakeVoice? voice, ILineSynthesizer? syn = null)
    {
        var f = new RuntimeFixture(syn, graphs: G());
        if (voice is not null) f.WithServices(f.Services with { Voice = voice });
        return f;
    }

    [Fact]
    public async Task NoResolver_AllPathsNull()
    {
        using var f = Make(null);
        var s = f.Session();
        Assert.Null(Assert.IsType<LineStep>(await s.StartAsync()).VoicePath);
        Assert.Null(Assert.IsType<LineStep>(await s.AdvanceAsync()).VoicePath);
        var c = Assert.IsType<ChoiceStep>(await s.AdvanceAsync());
        Assert.Null(c.PromptVoicePath);
        Assert.All(c.Options, o => Assert.Null(o.VoicePath));
    }

    [Fact]
    public async Task Line_choice_and_options_get_paths()
    {
        var voice = new FakeVoice();
        using var f = Make(voice);
        var s = f.Session(locale: "de");
        var line = Assert.IsType<LineStep>(await s.StartAsync());
        Assert.Equal("v/de/mira/l//k.l", line.VoicePath);
        var ai = Assert.IsType<LineStep>(await s.AdvanceAsync());
        Assert.Equal("res://x/{locale}/ai", ai.VoicePath);
        var c = Assert.IsType<ChoiceStep>(await s.AdvanceAsync());
        Assert.Equal("res://x/prompt", c.PromptVoicePath);
        Assert.Equal("res://x/a", c.Options[0].VoicePath);
        Assert.Equal("v/de/player/c/b/k.b", c.Options[1].VoicePath);
        Assert.Null(c.Options[2].VoicePath);
        var req = voice.Requests.Last(r => r.OptionId == "b");
        Assert.Equal(("main", "c", "player"), (req.GraphId, req.NodeId, req.SpeakerId));
        Assert.Equal("mira", voice.Requests.First(r => r.TextKey == "k.p").SpeakerId);
    }

    [Fact]
    public async Task GeneratedAiText_HasNoVoice()
    {
        var voice = new FakeVoice();
        using var f = Make(voice, new FakeSynthesizer());
        var s = f.Session();
        await s.StartAsync();
        var ai = Assert.IsType<LineStep>(await s.AdvanceAsync());
        Assert.True(ai.IsAiGenerated);
        Assert.Null(ai.VoicePath);
        Assert.Null(Assert.IsType<LineStep>(s.Refresh()).VoicePath);
    }

    [Fact]
    public async Task Restore_and_Refresh_give_same_paths()
    {
        var voice = new FakeVoice();
        using var f = Make(voice);
        var s = f.Session();
        await s.StartAsync();
        await s.AdvanceAsync();
        var step = await s.AdvanceAsync();
        var c = Assert.IsType<ChoiceStep>(step);
        foreach (var other in new[] { s.Refresh(), f.Engine.Restore(s.Snapshot()).Current })
        {
            var o = Assert.IsType<ChoiceStep>(other);
            Assert.Equal(c.PromptVoicePath, o.PromptVoicePath);
            Assert.Equal(c.Options, o.Options);
        }
    }
}
