using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using DialogKit.Serialization;
using DialogKit.Tests.Guards;
using Xunit;

namespace DialogKit.Tests.Docs;

/// <summary>The code of the quick start in docs/README.md, run against the demo content. Keep both in sync.</summary>
public class QuickStartTests
{
    [Fact]
    public async Task QuickStartCompilesAndPlaysAConversation()
    {
        var contentDir = Path.Combine(LayerGuardTests.RepoRoot(), "demo", "content");
        var output = new List<string>();
        var ended = 0;

        // ---- quick start begins
        var load = DialogContentLoader.Load(new FileSystemContentSource(contentDir), new DialogJsonSerializer());
        foreach (var issue in load.Issues) Console.Error.WriteLine($"{issue.Code}: {issue.Message}");

        var services = DialogServicesFactory.CreateInMemory(load.Database);
        using var engine = new DialogEngine(services);

        services.Events.Subscribe(DialogEventNames.Ended, e => ended++);

        var session = engine.CreateSessionForCharacter("hero", "mara_trader", "en");
        var step = await session.StartAsync();
        while (step is not EndStep)
        {
            if (step is LineStep line)
            {
                output.Add($"{line.SpeakerId}: {line.Text}");
                step = await session.AdvanceAsync();
            }
            else if (step is ChoiceStep choice)
            {
                foreach (var o in choice.Options)
                    output.Add($"[{o.Id}] {o.Text}{(o.Enabled ? "" : " (" + o.DisabledReason + ")")}");
                step = await session.ChooseAsync(choice.Options.Last(o => o.Enabled).Id);
            }
        }
        // ---- quick start ends

        Assert.NotEmpty(output);
        Assert.True(session.IsFinished);
        Assert.Equal(1, ended);
    }
}
