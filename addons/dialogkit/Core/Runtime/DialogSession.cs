using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Core;

/// <summary>Lets a collaborator add entries to a session's transcript (live role-play uses it).</summary>
public interface ITranscriptWriter
{
    void AppendTranscript(TranscriptEntry entry);
}

/// <summary>
/// Default <see cref="IDialogSession"/>. Runs nodes through per-kind executors until a user-facing step.
/// A run of more than <see cref="MaxAutomaticNodes"/> nodes without one is treated as an endless loop and throws.
/// </summary>
public sealed class DialogSession : IDialogSession, ITranscriptWriter, IStepHost
{
    /// <summary>Most non-user-facing nodes in a row before a <see cref="DialogException"/> is thrown.</summary>
    public const int MaxAutomaticNodes = 1000;

    private static readonly IReadOnlyDictionary<string, INodeExecutor> Executors = NodeExecutors.CreateDefault();

    private readonly DialogServices _services;
    private readonly string _locale;
    private readonly List<TranscriptEntry> _transcript = new();
    private DialogGraph _graph;
    private CharacterDef? _character;
    private string? _nodeId;
    private string? _generatedText;
    private DialogStep? _current;
    private bool _finished;

    internal DialogSession(DialogServices services, string sessionId, string playerId, DialogGraph graph, CharacterDef? character, string locale)
    {
        _services = services;
        SessionId = sessionId;
        PlayerId = playerId;
        _graph = graph;
        _character = character;
        _locale = locale;
        Conditions = new ConditionEvaluator(services.Registry);
        Effects = new EffectRunner(services.Registry);
    }

    public string SessionId { get; }
    public string PlayerId { get; }
    public DialogStep? Current => _current;
    public bool IsFinished => _finished;
    public IReadOnlyList<TranscriptEntry> Transcript => _transcript.ToArray();

    /// <summary>A fresh context for the current state.</summary>
    public DialogContext Context => new()
    {
        SessionId = SessionId,
        PlayerId = PlayerId,
        Graph = _graph,
        Character = _character,
        NodeId = _nodeId,
        Locale = _locale,
        Services = _services,
        Transcript = _transcript.ToArray(),
    };

    IConditionEvaluator IStepHost.Conditions => Conditions;
    IEffectRunner IStepHost.Effects => Effects;
    private IConditionEvaluator Conditions { get; }
    private IEffectRunner Effects { get; }

    public void AppendTranscript(TranscriptEntry entry) => _transcript.Add(entry);

    void IStepHost.Publish(string name, ParamBag payload) => Publish(name, payload);

    private void Publish(string name, ParamBag payload)
    {
        try
        {
            _services.Events.Publish(new DialogEvent(name, payload, Context.EventContext));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ReportListenerError(ex);
        }
    }

    private void ReportListenerError(Exception ex)
    {
        try
        {
            if (_services.OnListenerError is { } report) report(ex);
            else System.Diagnostics.Trace.TraceError("DialogKit event listener failed: " + ex);
        }
        catch (Exception)
        {
            // A faulty error sink must not break the session either.
        }
    }

    /// <inheritdoc />
    public Task<DialogStep> StartAsync(string? nodeId = null, CancellationToken ct = default)
    {
        if (_current is not null) throw new InvalidOperationException("The session was already started.");
        InitializeLocalVariables(_graph);
        Publish(DialogEventNames.Started, ParamBag.Empty);
        return RunAsync(nodeId ?? _graph.EntryNodeId, ct);
    }

    /// <inheritdoc />
    public Task<DialogStep> AdvanceAsync(CancellationToken ct = default)
    {
        if (_current is not LineStep line)
            throw new InvalidOperationException("Advance is only valid after a line.");
        var next = _graph.FindNode(line.NodeId!) switch
        {
            LineNode l => l.Next,
            AiLineNode a => a.Next,
            _ => throw new DialogException($"Node '{line.NodeId}' is not a line."),
        };
        return RunAsync(next, ct);
    }

    /// <inheritdoc />
    public Task<DialogStep> ChooseAsync(string optionId, CancellationToken ct = default)
    {
        if (_current is not ChoiceStep step)
            throw new InvalidOperationException("Choose is only valid on a choice.");
        var presented = step.Options.FirstOrDefault(o => o.Id == optionId)
            ?? throw new ArgumentException($"Option '{optionId}' is not available.", nameof(optionId));
        if (!presented.Enabled) throw new InvalidOperationException($"Option '{optionId}' is disabled.");

        var node = (ChoiceNode)_graph.FindNode(step.NodeId!)!;
        var option = node.Options.First(o => o.Id == optionId);

        _services.Visits.RecordOptionChosen(PlayerId, _graph.Id, option.Id);
        AppendTranscript(new TranscriptEntry(Speakers.Player, presented.Text, node.Id, option.Id));
        Effects.Apply(option.Effects, Context);
        foreach (var e in option.Events) Publish(e.Name, e.Payload);
        Publish(DialogEventNames.OptionChosen, ParamBag.Of(("option", option.Id), ("node", node.Id)));
        return RunAsync(option.Target, ct);
    }

    /// <inheritdoc />
    public DialogStep Refresh()
    {
        if (_current is null) throw new InvalidOperationException("The session has not been started.");
        if (_finished || _current is EndStep) return _current;
        return Render(_current.NodeId!, _generatedText);
    }

    /// <inheritdoc />
    public DialogSnapshot Snapshot()
    {
        if (_current is null) throw new InvalidOperationException("The session has not been started.");
        return new DialogSnapshot(SessionId, PlayerId, _graph.Id, _character?.Id, _finished ? null : _current.NodeId,
            _locale, _transcript.ToArray(), _generatedText, _finished ? (_current as EndStep)?.Outcome : null);
    }

    /// <summary>Rebuilds a session at the snapshot's step without publishing events, applying effects or calling the AI.</summary>
    internal static DialogSession Restore(DialogServices services, DialogSnapshot snapshot, DialogGraph graph, CharacterDef? character)
    {
        var session = new DialogSession(services, snapshot.SessionId, snapshot.PlayerId, graph, character, snapshot.Locale);
        session._transcript.AddRange(snapshot.Transcript);
        session.RestoreStep(snapshot);
        return session;
    }

    private void RestoreStep(DialogSnapshot snapshot)
    {
        if (snapshot.NodeId is null)
        {
            _finished = true;
            _current = new EndStep(null, snapshot.Outcome);
            return;
        }
        Render(snapshot.NodeId, snapshot.CurrentGeneratedText);
    }

    /// <summary>Renders the resting step at <paramref name="nodeId"/> without events, effects, visits, transcript writes or AI calls.</summary>
    private DialogStep Render(string nodeId, string? generatedText)
    {
        _nodeId = nodeId;
        var ctx = Context;
        _current = _graph.FindNode(nodeId) switch
        {
            LineNode l => StepRenderer.Line(l, ctx),
            AiLineNode a => StepRenderer.AiLine(a, ctx, generatedText),
            ChoiceNode c => StepRenderer.Choice(c, ctx, Conditions),
            null => throw new DialogException($"Unknown node '{nodeId}' in graph '{_graph.Id}'."),
            var other => throw new DialogException($"Node '{other.Id}' ({other.Kind}) is not a resting step."),
        };
        _generatedText = generatedText;
        return _current;
    }

    private async Task<DialogStep> RunAsync(string? startNodeId, CancellationToken ct)
    {
        var nextId = startNodeId;
        for (var count = 0; ; count++)
        {
            ct.ThrowIfCancellationRequested();
            if (nextId is null) return Finish(null);
            if (count >= MaxAutomaticNodes)
                throw new DialogException($"More than {MaxAutomaticNodes} nodes ran without a line or choice (endless loop in '{_graph.Id}'?).");

            var node = _graph.FindNode(nextId) ?? throw new DialogException($"Unknown node '{nextId}' in graph '{_graph.Id}'.");
            Enter(node);
            var executor = Executors.GetValueOrDefault(node.Kind) ?? throw new DialogException($"No executor for node kind '{node.Kind}'.");
            switch (await executor.ExecuteAsync(node, this, ct).ConfigureAwait(false))
            {
                case ShowStep show:
                    _current = show.Step;
                    _generatedText = show.GeneratedText;
                    return show.Step;
                case GoTo go:
                    nextId = go.NodeId;
                    break;
                case JumpTo jump:
                    SwitchGraph(jump.GraphId);
                    nextId = jump.NodeId ?? _graph.EntryNodeId;
                    break;
                case FinishDialog end:
                    return Finish(end.Outcome);
            }
        }
    }

    private void Enter(DialogNode node)
    {
        _nodeId = node.Id;
        _services.Visits.RecordVisit(PlayerId, _graph.Id, node.Id);
        Publish(DialogEventNames.NodeEntered, ParamBag.Of(("node", node.Id), ("kind", node.Kind)));
    }

    private DialogStep Finish(string? outcome)
    {
        _finished = true;
        _generatedText = null;
        _current = new EndStep(_nodeId, outcome);
        Publish(DialogEventNames.Ended, ParamBag.Of(("outcome", outcome)));
        return _current;
    }

    private void SwitchGraph(string? graphId)
    {
        if (graphId is null || graphId == _graph.Id) return;
        var graph = _services.Content.GetGraph(graphId) ?? throw new DialogException($"Unknown dialog graph '{graphId}'.");
        if (graph.CharacterId is not null && graph.CharacterId != _character?.Id)
            _character = _services.Content.GetCharacter(graph.CharacterId) ?? throw new DialogException($"Unknown character '{graph.CharacterId}'.");
        _graph = graph;
        InitializeLocalVariables(graph);
    }

    /// <summary>Seeds dialog-scoped variables that this session has not set yet.</summary>
    private void InitializeLocalVariables(DialogGraph graph)
    {
        foreach (var (name, value) in graph.LocalVariables)
        {
            var key = new VariableKey(VariableScope.Dialog, SessionId, name);
            if (_services.Variables.Get(key) is null) _services.Variables.Set(key, value);
        }
    }
}
