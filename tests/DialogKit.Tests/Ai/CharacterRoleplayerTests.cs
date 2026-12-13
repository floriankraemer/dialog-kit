using System.Linq;
using System.Threading.Tasks;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.Tests.Ai.Fakes;
using Xunit;

namespace DialogKit.Tests.Ai;

public class CharacterRoleplayerTests
{
    private static readonly PresentedOption[] Options =
    {
        new("buy", "I want to buy something.", true, null),
        new("sell", "I want to sell.", true, null),
        new("secret", "Tell me the secret.", false, "Locked"),
    };

    private static (CharacterRoleplayer rp, MockAiProvider mock, RoleplayRequest req) Setup(string reply, string text = "what do you sell?")
    {
        var w = new AiTestWorld();
        var ch = new CharacterDef { Id = "anna", Name = new LocalizedText("", "Anna") };
        var ctx = w.Context(ch, transcript: new[] { new TranscriptEntry("anna", "Welcome.", "a") });
        var mock = new MockAiProvider(reply);
        return (new CharacterRoleplayer(mock, new PersonaPromptBuilder(), new CharacterRoleplayerOptions { Model = "m" }), mock,
            new RoleplayRequest(ctx, text, Options));
    }

    [Fact]
    public async Task PromptListsOnlyEnabledOptionsAndSendsPlayerText()
    {
        var (rp, mock, req) = Setup("{\"reply\":\"Take a look.\",\"option\":\"buy\"}");
        var r = await rp.ReplyAsync(req);

        Assert.Equal("Take a look.", r.Text);
        Assert.Equal("buy", r.MatchedOptionId);
        var sent = mock.Requests[0];
        Assert.Contains("{\"reply\":\"<your spoken line>\",\"option\":\"<option id or null>\"}", sent.SystemPrompt);
        Assert.Contains("- buy: I want to buy something.", sent.SystemPrompt);
        Assert.Contains("- sell: I want to sell.", sent.SystemPrompt);
        Assert.DoesNotContain("secret", sent.SystemPrompt);
        Assert.Equal(new[]
        {
            new AiMessage(AiRole.User, "(The conversation begins.)"),
            new AiMessage(AiRole.Assistant, "Welcome."),
            new AiMessage(AiRole.User, "what do you sell?"),
        }, sent.Messages.ToArray());
    }

    [Theory]
    [InlineData("```json\n{\"reply\":\"Sure.\",\"option\":\"sell\"}\n```", "Sure.", "sell")]
    [InlineData("Here you go: {\"reply\":\"Sure.\",\"option\":null} hope it helps", "Sure.", null)]
    [InlineData("{\"reply\":\"Sure.\"}", "Sure.", null)]
    [InlineData("{\"reply\":\"Sure.\",\"option\":\"secret\"}", "Sure.", null)]   // disabled option
    [InlineData("{\"reply\":\"Sure.\",\"option\":\"nonsense\"}", "Sure.", null)]  // unknown option
    [InlineData("{\"reply\":\"Sure.\",\"option\":\"null\"}", "Sure.", null)]
    [InlineData("{\"reply\":\"Sure.\",\"option\":\"\"}", "Sure.", null)]
    [InlineData("Just plain text answer.", "Just plain text answer.", null)]
    [InlineData("{broken json \"reply\"", "{broken json \"reply\"", null)]
    [InlineData("{\"other\":1}", "{\"other\":1}", null)]
    public async Task ParsesRobustly(string raw, string text, string? option)
    {
        var (rp, _, req) = Setup(raw);
        var r = await rp.ReplyAsync(req);
        Assert.Equal(text, r.Text);
        Assert.Equal(option, r.MatchedOptionId);
    }

    [Fact]
    public async Task EmptyReplyThrows()
    {
        var (rp, _, req) = Setup("{\"reply\":\"  \",\"option\":null}");
        await Assert.ThrowsAsync<DialogAiException>(() => rp.ReplyAsync(req));
    }
}
