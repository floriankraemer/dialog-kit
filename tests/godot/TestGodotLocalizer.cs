using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using Godot;

namespace DialogKit.GodotTests;

public class TestGodotLocalizer
{
    public void Run(T t)
    {
        var de = new Translation { Locale = "de" };
        de.AddMessage("greet", "Hallo {name}");
        de.AddMessage("empty", "");
        TranslationServer.AddTranslation(de);
        try
        {
            var loc = new GodotLocalizer();
            t.Eq(loc.Translate(new LocalizedText("greet", "Hello"), "de"), "Hallo {name}", "translated without args");
            t.Eq(loc.Translate(new LocalizedText("greet", "Hello"), "de",
                new Dictionary<string, object?> { ["name"] = "Bob" }), "Hallo Bob", "placeholder replaced");
            t.Eq(loc.Translate(new LocalizedText("greet", "Hello {name}"), "fr",
                new Dictionary<string, object?> { ["name"] = "Bob" }), "Hello Bob", "unknown locale uses fallback with args");
            t.Eq(loc.Translate(new LocalizedText("nope", "Fallback"), "de"), "Fallback", "unknown key uses fallback");
            t.Eq(loc.Translate(new LocalizedText("empty", "Fb"), "de"), "Fb", "empty translation uses fallback");
            t.Eq(loc.Translate(new LocalizedText("", "Plain"), "de"), "Plain", "no key uses fallback");
            t.Check(loc.HasKey("greet", "de"), "HasKey true");
            t.Check(!loc.HasKey("greet", "fr"), "HasKey false for other locale");
            t.Check(!loc.HasKey("nope", "de"), "HasKey false for unknown key");
            t.Check(!loc.HasKey("empty", "de"), "HasKey false for empty text");

            var domainLoc = new GodotLocalizer("dialogkit_test_domain");
            t.Eq(domainLoc.Translate(new LocalizedText("greet", "Hello"), "de"), "Hello", "other domain does not see server translations");
            var dom = TranslationServer.GetOrAddDomain("dialogkit_test_domain");
            var dt = new Translation { Locale = "de" };
            dt.AddMessage("greet", "Servus");
            dom.AddTranslation(dt);
            t.Eq(domainLoc.Translate(new LocalizedText("greet", "Hello"), "de"), "Servus", "domain translation used");
            TranslationServer.RemoveDomain("dialogkit_test_domain");
        }
        finally
        {
            TranslationServer.RemoveTranslation(de);
        }
        t.Eq(new GodotLocalizer().Translate(new LocalizedText("greet", "Hello"), "de"), "Hello", "removed translation gone");
    }
}
