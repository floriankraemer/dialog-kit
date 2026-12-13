using System.Collections.Generic;
using DialogKit.Ai;
using Xunit;

namespace DialogKit.Tests.Ai;

public class AiProviderFactoryTests
{
    private static Dictionary<string, string> Env(params (string, string)[] kv)
    {
        var d = new Dictionary<string, string>();
        foreach (var (k, v) in kv) d[k] = v;
        return d;
    }

    [Theory]
    [InlineData("anthropic", typeof(AnthropicProvider))]
    [InlineData("Ollama", typeof(OllamaProvider))]
    [InlineData("mock", typeof(MockAiProvider))]
    public void CreatesProviderByName(string name, System.Type type)
    {
        var env = Env(("DIALOGKIT_AI_PROVIDER", name), ("ANTHROPIC_API_KEY", "k"));
        Assert.IsType(type, AiProviderFactory.Create(k => env.GetValueOrDefault(k)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("none")]
    [InlineData("")]
    [InlineData("bogus")]
    public void ReturnsNullWhenDisabledOrUnknown(string? name)
    {
        var env = Env(("ANTHROPIC_API_KEY", "k"));
        if (name != null) env["DIALOGKIT_AI_PROVIDER"] = name;
        Assert.Null(AiProviderFactory.Create(k => env.GetValueOrDefault(k)));
    }

    [Fact]
    public void AnthropicWithoutKeyReturnsNull()
    {
        var env = Env(("DIALOGKIT_AI_PROVIDER", "anthropic"));
        Assert.Null(AiProviderFactory.Create(k => env.GetValueOrDefault(k)));
    }
}
