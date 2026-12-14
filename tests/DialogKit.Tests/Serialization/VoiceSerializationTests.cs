using System.Linq;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Serialization;

public class VoiceSerializationTests
{
    private readonly DialogJsonSerializer _s = new();

    private static DialogGraph G(bool voiced) => new()
    {
        Id = "g", EntryNodeId = "l",
        Nodes = new DialogNode[]
        {
            new LineNode { Id = "l", Text = new LocalizedText("k", "Hi"), Voice = voiced ? "res://v/{locale}/hi.ogg" : null, Next = "ai" },
            new AiLineNode { Id = "ai", Fallback = new LocalizedText("k2", "fb"), Voice = voiced ? "res://v/ai.ogg" : null, Next = "c" },
            new ChoiceNode
            {
                Id = "c", Prompt = new LocalizedText("", "?"), PromptVoice = voiced ? "res://v/p.ogg" : null,
                Options = new[] { new DialogOption { Id = "o", Text = new LocalizedText("", "x"), Voice = voiced ? "res://v/o.ogg" : null } },
            },
        },
    };

    [Fact]
    public void Voice_fields_round_trip()
    {
        var json = _s.Write(G(true));
        var g = _s.ReadGraph(json);
        Assert.Equal("res://v/{locale}/hi.ogg", ((LineNode)g.FindNode("l")!).Voice);
        Assert.Equal("res://v/ai.ogg", ((AiLineNode)g.FindNode("ai")!).Voice);
        var c = (ChoiceNode)g.FindNode("c")!;
        Assert.Equal("res://v/p.ogg", c.PromptVoice);
        Assert.Equal("res://v/o.ogg", c.Options.Single().Voice);
        Assert.Equal(json, _s.Write(g));
        Assert.Contains("\"prompt_voice\"", json);
    }

    [Fact]
    public void Voice_is_omitted_when_null()
    {
        var json = _s.Write(G(false));
        Assert.DoesNotContain("voice", json);
        Assert.Null(((LineNode)_s.ReadGraph(json).FindNode("l")!).Voice);
    }

    [Fact]
    public void Fragments_carry_voice()
    {
        var opt = new DialogOption { Id = "o", Voice = "res://a.ogg" };
        Assert.Equal("res://a.ogg", DialogJsonFragments.ReadOption(DialogJsonFragments.WriteOption(opt)).Voice);
    }
}
