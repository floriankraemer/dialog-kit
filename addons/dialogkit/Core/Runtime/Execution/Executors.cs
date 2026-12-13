using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Core;

internal sealed class LineExecutor : NodeExecutor<LineNode>
{
    public override string Kind => NodeKinds.Line;

    protected override Task<NodeOutcome> ExecuteAsync(LineNode node, IStepHost host, CancellationToken ct)
    {
        var step = StepRenderer.Line(node, host.Context);
        LineAnnouncer.Announce(step, host);
        return Done(new ShowStep(step));
    }
}

/// <summary>Records a shown line in the transcript and publishes <c>line.shown</c>.</summary>
internal static class LineAnnouncer
{
    public static void Announce(LineStep step, IStepHost host)
    {
        host.AppendTranscript(new TranscriptEntry(step.SpeakerId, step.Text, step.NodeId!));
        host.Publish(DialogEventNames.LineShown, ParamBag.Of(("speaker", step.SpeakerId), ("text", step.Text)));
    }
}

/// <summary>
/// Presents the options. When none is presentable the dialog ends with a null outcome (a dead-end choice
/// must never leave the player stuck).
/// </summary>
internal sealed class ChoiceExecutor : NodeExecutor<ChoiceNode>
{
    public override string Kind => NodeKinds.Choice;

    protected override Task<NodeOutcome> ExecuteAsync(ChoiceNode node, IStepHost host, CancellationToken ct)
    {
        var ctx = host.Context;
        var step = StepRenderer.Choice(node, ctx, host.Conditions);
        if (step.Options.Count == 0) return Done(new FinishDialog(null));
        if (step.Prompt is not null)
            host.AppendTranscript(new TranscriptEntry(StepRenderer.Speaker(null, ctx), step.Prompt, node.Id));
        return Done(new ShowStep(step));
    }
}

internal sealed class BranchExecutor : NodeExecutor<BranchNode>
{
    public override string Kind => NodeKinds.Branch;

    protected override Task<NodeOutcome> ExecuteAsync(BranchNode node, IStepHost host, CancellationToken ct)
    {
        var route = node.Routes.FirstOrDefault(r => host.Conditions.Evaluate(r.Condition, host.Context));
        return Done(new GoTo(route?.Target ?? node.DefaultTarget));
    }
}

internal sealed class ActionExecutor : NodeExecutor<ActionNode>
{
    public override string Kind => NodeKinds.Action;

    protected override Task<NodeOutcome> ExecuteAsync(ActionNode node, IStepHost host, CancellationToken ct)
    {
        host.Effects.Apply(node.Effects, host.Context);
        foreach (var e in node.Events) host.Publish(e.Name, e.Payload);
        return Done(new GoTo(node.Next));
    }
}

internal sealed class JumpExecutor : NodeExecutor<JumpNode>
{
    public override string Kind => NodeKinds.Jump;

    protected override Task<NodeOutcome> ExecuteAsync(JumpNode node, IStepHost host, CancellationToken ct) =>
        Done(new JumpTo(node.GraphId, node.NodeId));
}

internal sealed class EndExecutor : NodeExecutor<EndNode>
{
    public override string Kind => NodeKinds.End;

    protected override Task<NodeOutcome> ExecuteAsync(EndNode node, IStepHost host, CancellationToken ct)
    {
        foreach (var e in node.Events) host.Publish(e.Name, e.Payload);
        return Done(new FinishDialog(node.Outcome));
    }
}

internal sealed class CustomExecutor : NodeExecutor<CustomNode>
{
    public override string Kind => NodeKinds.Custom;

    protected override Task<NodeOutcome> ExecuteAsync(CustomNode node, IStepHost host, CancellationToken ct)
    {
        var ctx = host.Context;
        var handler = ctx.Services.Registry.GetNode(node.Type) ?? throw new UnknownHandlerException("node", node.Type);
        return Done(new GoTo(handler.Execute(node, ctx)));
    }
}

/// <summary>
/// Asks the synthesizer for the line text. No synthesizer, an error, an empty answer or a timeout
/// (<see cref="DialogServices.AiTimeout"/>) all fall back to the authored text; only the caller's own
/// cancellation propagates.
/// </summary>
internal sealed class AiLineExecutor : NodeExecutor<AiLineNode>
{
    public override string Kind => NodeKinds.AiLine;

    protected override async Task<NodeOutcome> ExecuteAsync(AiLineNode node, IStepHost host, CancellationToken ct)
    {
        var (generated, failure) = await TrySynthesizeAsync(node, host.Context, ct).ConfigureAwait(false);
        var step = StepRenderer.AiLine(node, host.Context, generated);
        if (failure is not null)
            host.Publish(DialogEventNames.AiFallback, ParamBag.Of(("node", node.Id), ("reason", failure)));
        LineAnnouncer.Announce(step, host);
        return new ShowStep(step, generated);
    }

    /// <summary>Text or null (fallback); failure is the fallback reason, null when no AI was attempted.</summary>
    private static async Task<(string? Text, string? Failure)> TrySynthesizeAsync(AiLineNode node, DialogContext ctx, CancellationToken ct)
    {
        var synthesizer = ctx.Services.Synthesizer;
        if (synthesizer is null) return (null, null);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(ctx.Services.AiTimeout);
        try
        {
            var work = synthesizer.SynthesizeAsync(node, ctx, linked.Token);
            // Observe late failures of an abandoned call.
            _ = work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            var expired = Task.Delay(Timeout.Infinite, linked.Token);
            if (await Task.WhenAny(work, expired).ConfigureAwait(false) != work)
            {
                ct.ThrowIfCancellationRequested();
                return (null, "timeout");
            }
            var text = await work.ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? (null, "empty") : (text, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return (null, "timeout");
        }
        catch (Exception ex)
        {
            // Only DialogException messages (incl. the scrubbed DialogAiException) are included (messages are scrubbed of secrets); other types report just their name.
            return (null, ex is DialogException ? $"{ex.GetType().Name}: {ex.Message}" : ex.GetType().Name);
        }
    }
}

/// <summary>The built-in executors by node kind.</summary>
internal static class NodeExecutors
{
    public static IReadOnlyDictionary<string, INodeExecutor> CreateDefault() =>
        new INodeExecutor[]
        {
            new LineExecutor(), new ChoiceExecutor(), new BranchExecutor(), new ActionExecutor(),
            new JumpExecutor(), new AiLineExecutor(), new EndExecutor(), new CustomExecutor(),
        }.ToDictionary(e => e.Kind, StringComparer.Ordinal);
}
