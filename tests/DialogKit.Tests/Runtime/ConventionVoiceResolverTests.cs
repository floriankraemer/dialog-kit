using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Runtime;

public class ConventionVoiceResolverTests
{
    private static VoiceRequest Req(string key = "k1", string locale = "de_AT", string? ov = null, string? option = null) =>
        new(key, locale, "mira", "main", "n1", option, ov);

    private static (ConventionVoiceResolver R, List<string> Probed) Make(string[] existing, string pattern = ConventionVoiceResolver.DefaultPattern, string? fallback = null)
    {
        var probed = new List<string>();
        var set = existing.ToHashSet();
        return (new ConventionVoiceResolver(p => { probed.Add(p); return set.Contains(p); }, pattern, fallback), probed);
    }

    [Fact]
    public void Substitutes_all_tokens()
    {
        var (r, _) = Make(new[] { "res://v/de_AT/mira/main/n1/opt/k1.ogg" }, "res://v/{locale}/{speaker}/{graph}/{node}/{option}/{key}");
        Assert.Equal("res://v/de_AT/mira/main/n1/opt/k1.ogg", r.Resolve(Req(option: "opt")));
    }

    [Fact]
    public void Locale_order_is_exact_then_language_then_fallback()
    {
        var (r, probed) = Make(new[] { "res://voice/en/k1.wav" }, fallback: "en");
        Assert.Equal("res://voice/en/k1.wav", r.Resolve(Req()));
        Assert.Equal("res://voice/de_AT/k1.ogg", probed[0]);
        Assert.True(probed.IndexOf("res://voice/de/k1.mp3") < probed.IndexOf("res://voice/en/k1.ogg"));
        Assert.True(probed.IndexOf("res://voice/de_AT/k1.mp3") < probed.IndexOf("res://voice/de/k1.ogg"));
    }

    [Fact]
    public void Language_beats_fallback()
    {
        var (r, _) = Make(new[] { "res://voice/de/k1.ogg", "res://voice/en/k1.ogg" }, fallback: "en");
        Assert.Equal("res://voice/de/k1.ogg", r.Resolve(Req()));
    }

    [Fact]
    public void Extensions_are_probed_in_order()
    {
        var (r, _) = Make(new[] { "res://voice/de_AT/k1.mp3", "res://voice/de_AT/k1.wav" });
        Assert.Equal("res://voice/de_AT/k1.wav", r.Resolve(Req()));
    }

    [Fact]
    public void Pattern_with_extension_is_not_extended()
    {
        var (r, probed) = Make(new[] { "res://v/de_AT/k1.opus" }, "res://v/{locale}/{key}.opus");
        Assert.Equal("res://v/de_AT/k1.opus", r.Resolve(Req()));
        Assert.Single(probed);
    }

    [Fact]
    public void Key_with_dots_still_gets_extensions()
    {
        var (r, _) = Make(new[] { "res://voice/en/npc.mira.hi.ogg" });
        Assert.Equal("res://voice/en/npc.mira.hi.ogg", r.Resolve(Req("npc.mira.hi", "en")));
    }

    [Fact]
    public void Override_replaces_pattern_and_uses_locale_order()
    {
        var (r, _) = Make(new[] { "res://custom/de/x.ogg" });
        Assert.Equal("res://custom/de/x.ogg", r.Resolve(Req(ov: "res://custom/{locale}/x")));
    }

    [Fact]
    public void Override_without_locale_token_is_probed_once()
    {
        var (r, probed) = Make(new[] { "res://custom/x.ogg" }, fallback: "en");
        Assert.Equal("res://custom/x.ogg", r.Resolve(Req(ov: "res://custom/x.ogg")));
        Assert.Single(probed);
        var (r2, probed2) = Make(System.Array.Empty<string>(), fallback: "en");
        Assert.Null(r2.Resolve(Req(ov: "res://custom/x")));
        Assert.Equal(3, probed2.Count);
    }

    [Fact]
    public void Override_works_with_empty_key()
    {
        var (r, _) = Make(new[] { "res://custom/x.ogg" });
        Assert.Equal("res://custom/x.ogg", r.Resolve(Req("", ov: "res://custom/x")));
    }

    [Fact]
    public void Empty_key_without_override_is_null_and_probes_nothing()
    {
        var (r, probed) = Make(new[] { "res://voice/de_AT/.ogg" });
        Assert.Null(r.Resolve(Req("")));
        Assert.Empty(probed);
    }

    [Fact]
    public void Nothing_exists_is_null()
    {
        var (r, _) = Make(System.Array.Empty<string>(), fallback: "en");
        Assert.Null(r.Resolve(Req()));
    }

    [Fact]
    public void Coinciding_locales_are_probed_once()
    {
        var (r, probed) = Make(System.Array.Empty<string>(), fallback: "de");
        Assert.Null(r.Resolve(Req(locale: "de")));
        Assert.Equal(3, probed.Count);
        Assert.Equal(probed.Count, probed.Distinct().Count());
    }
}
