using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Core;

/// <summary>What a node executor may use of the running session.</summary>
internal interface IStepHost
{
    DialogContext Context { get; }
    IConditionEvaluator Conditions { get; }
    IEffectRunner Effects { get; }
    void AppendTranscript(TranscriptEntry entry);
    void Publish(string name, ParamBag payload);
}

/// <summary>Executes one kind of node (strategy). Registered by kind id in <see cref="NodeExecutors"/>.</summary>
internal interface INodeExecutor
{
    string Kind { get; }
    Task<NodeOutcome> ExecuteAsync(DialogNode node, IStepHost host, CancellationToken ct);
}

/// <summary>Typed base so executors do not cast.</summary>
internal abstract class NodeExecutor<TNode> : INodeExecutor where TNode : DialogNode
{
    public abstract string Kind { get; }

    public Task<NodeOutcome> ExecuteAsync(DialogNode node, IStepHost host, CancellationToken ct) =>
        ExecuteAsync((TNode)node, host, ct);

    protected abstract Task<NodeOutcome> ExecuteAsync(TNode node, IStepHost host, CancellationToken ct);

    protected static Task<NodeOutcome> Done(NodeOutcome outcome) => Task.FromResult(outcome);
}
