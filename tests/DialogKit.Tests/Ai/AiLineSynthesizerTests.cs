using System.Linq;
using System.Threading.Tasks;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.Tests.Ai.Fakes;
using Xunit;

namespace DialogKit.Tests.Ai;

public class AiLineSynthesizerTests
{
    private static (AiLineSynthesizer synth, MockAiProvider mock, DialogContext ctx) Setup(string reply, params TranscriptEntry[] transcript)
    {
        var w = new AiTestWorld();
        var ch = new CharacterDef { Id = "anna", Name = new LocalizedText("", "Anna"), Persona = new Persona { Description = "Innkeeper." } };
        var ctx = w.Context(ch, transcript: transcript);
        var mock = new MockAiProvider(reply);
        var synth = new AiLineSynthesizer(mock, new PersonaPromptBuilder(), new AiLineSynthesizerOptions { Model = "m1", Temperature = 0.5 });
        return (synth, mock, ctx);
    }

    private static AiLineNode Node(string instr = "greet the player", int max = 123) =>
        new() { Id = "n", Instruction = instr, MaxTokens = max };

    [Fact]
    public async Task MapsTranscriptToAlternatingMessagesAndAppendsInstruction()
    {
        var (s, mock, ctx) = Setup("Hello.",
            new TranscriptEntry("anna", "Welcome.", "a"),
            new TranscriptEntry("anna", "Sit down.", "b"),
            new TranscriptEntry(Speakers.Player, "Thanks.", "c", "o1"),
            new TranscriptEntry("anna", "Ale?", "d"));

        await s.SynthesizeAsync(Node(), ctx);

        var req = Assert.Single(mock.Requests);
        Assert.Equal(123, req.MaxTokens);
        Assert.Equal("m1", req.Model);
        Assert.Equal(0.5, req.Temperature);
        Assert.Contains("You are Anna.", req.SystemPrompt);
        Assert.Equal(new[]
        {
            new AiMessage(AiRole.User, "(The conversation begins.)"),
            new AiMessage(AiRole.Assistant, "Welcome.\nSit down."),
            new AiMessage(AiRole.User, "Thanks."),
            new AiMessage(AiRole.Assistant, "Ale?"),
            new AiMessage(AiRole.User, "Say your next line. Goal: greet the player"),
        }, req.Messages.ToArray());
    }

    [Fact]
    public async Task InstructionMergesIntoTrailingUserMessage()
    {
        var (s, mock, ctx) = Setup("Hi.", new TranscriptEntry(Speakers.Player, "Hello?", "a"));
        await s.SynthesizeAsync(Node(), ctx);
        Assert.Equal(new[] { new AiMessage(AiRole.User, "Hello?\nSay your next line. Goal: greet the player") },
            mock.Requests[0].Messages.ToArray());
    }

    [Fact]
    public async Task EmptyTranscriptSendsOnlyInstruction()
    {
        var (s, mock, ctx) = Setup("Hi.");
        await s.SynthesizeAsync(Node("", 10), ctx);
        Assert.Equal(new[] { new AiMessage(AiRole.User, "Say your next line.") }, mock.Requests[0].Messages.ToArray());
    }

    [Theory]
    [InlineData("  Hello there.  ", "Hello there.")]
    [InlineData("\"Hello there.\"", "Hello there.")]
    [InlineData("\u201CHello there.\u201D", "Hello there.")]
    [InlineData("\u201EHallo.\u201C", "Hallo.")]
    [InlineData("\u00ABSalut.\u00BB", "Salut.")]
    [InlineData("First paragraph.\n\nSecond paragraph.", "First paragraph.")]
    [InlineData("\"Quoted.\"\n\nMore.", "Quoted.")]
    [InlineData("He said \"hi\" to me.", "He said \"hi\" to me.")]
    public async Task PostProcessesReply(string raw, string expected)
    {
        var (s, _, ctx) = Setup(raw);
        Assert.Equal(expected, await s.SynthesizeAsync(Node(), ctx));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    [InlineData("\"\"")]
    public async Task EmptyResultThrowsDialogAiException(string raw)
    {
        var (s, _, ctx) = Setup(raw);
        await Assert.ThrowsAsync<DialogAiException>(() => s.SynthesizeAsync(Node(), ctx));
    }
}
