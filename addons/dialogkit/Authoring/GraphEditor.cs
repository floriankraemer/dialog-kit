using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>Describes one finished edit (or undo/redo): what happened and which nodes a view must refresh.</summary>
public sealed record GraphChange(string Description, IReadOnlyList<string> AffectedNodeIds);

/// <summary>
/// The editable document over an immutable <see cref="DialogGraph"/>. Every operation validates its input (throwing
/// <see cref="DialogException"/> and leaving the graph untouched), produces a new graph snapshot and is one undo step.
/// Graph editors and MCP tools share this class so editing rules live in one place. Not thread-safe.
/// </summary>
public sealed partial class GraphEditor
{
    /// <summary>Default maximum number of undo steps.</summary>
    public const int DefaultUndoLimit = 200;

    /// <summary>Horizontal distance used to place a new node next to an existing one.</summary>
    public const float DefaultColumnWidth = 320;

    private sealed record Step(DialogGraph Before, DialogGraph After, GraphChange Change);

    private readonly int _undoLimit;
    private readonly List<Step> _undo = new();
    private readonly List<Step> _redo = new();
    private DialogGraph _graph;
    private DialogGraph _saved;
    private List<string>? _batchAffected;

    /// <param name="graph">The graph to edit.</param>
    /// <param name="undoLimit">Most undo steps kept; the oldest are dropped first.</param>
    public GraphEditor(DialogGraph graph, int undoLimit = DefaultUndoLimit)
    {
        if (undoLimit < 1) throw new ArgumentOutOfRangeException(nameof(undoLimit), "The undo limit must be at least 1.");
        _graph = graph ?? throw new ArgumentNullException(nameof(graph));
        _saved = graph;
        _undoLimit = undoLimit;
    }

    /// <summary>The current graph snapshot.</summary>
    public DialogGraph Graph => _graph;

    /// <summary>True when the graph differs from the one at the last <see cref="MarkSaved"/> (or construction).</summary>
    public bool IsDirty => !ReferenceEquals(_graph, _saved);

    /// <summary>Optional node chosen in a view; new nodes are placed to its right. Not part of undo history.</summary>
    public string? SelectedNodeId { get; set; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Raised after every edit, undo and redo (once per <see cref="Batch"/>).</summary>
    public event Action<GraphChange>? Changed;

    /// <summary>Remembers the current graph as the saved state.</summary>
    public void MarkSaved() => _saved = _graph;

    /// <summary>Reverts the last step.</summary>
    /// <exception cref="DialogException">Nothing to undo.</exception>
    public void Undo()
    {
        if (_undo.Count == 0) throw new DialogException("Nothing to undo.");
        var step = Pop(_undo);
        _redo.Add(step);
        _graph = step.Before;
        Changed?.Invoke(new GraphChange("Undo: " + step.Change.Description, step.Change.AffectedNodeIds));
    }

    /// <summary>Re-applies the last undone step.</summary>
    /// <exception cref="DialogException">Nothing to redo.</exception>
    public void Redo()
    {
        if (_redo.Count == 0) throw new DialogException("Nothing to redo.");
        var step = Pop(_redo);
        _undo.Add(step);
        _graph = step.After;
        Changed?.Invoke(new GraphChange("Redo: " + step.Change.Description, step.Change.AffectedNodeIds));
    }

    /// <summary>
    /// Runs several operations as one undo step with one <see cref="Changed"/> event. When <paramref name="body"/>
    /// throws, every change is rolled back. Nested batches join the outer one.
    /// </summary>
    public void Batch(string description, Action<GraphEditor> body)
    {
        if (_batchAffected is not null)
        {
            body(this);
            return;
        }

        var start = _graph;
        _batchAffected = new List<string>();
        try
        {
            body(this);
        }
        catch
        {
            _graph = start;
            throw;
        }
        finally
        {
            var affected = _batchAffected;
            _batchAffected = null;
            if (!ReferenceEquals(_graph, start)) Record(start, _graph, new GraphChange(description, affected.Distinct().ToList()));
        }
    }

    /// <summary>Applies <paramref name="change"/> to the current graph as one step. Throws leave the graph untouched.</summary>
    private void Edit(string description, IEnumerable<string> affected, Func<DialogGraph, DialogGraph> change)
    {
        var before = _graph;
        var after = change(before);
        _graph = after;
        var ids = affected.Distinct().ToList();
        if (_batchAffected is not null) _batchAffected.AddRange(ids);
        else Record(before, after, new GraphChange(description, ids));
    }

    private void Record(DialogGraph before, DialogGraph after, GraphChange change)
    {
        _redo.Clear();
        _undo.Add(new Step(before, after, change));
        if (_undo.Count > _undoLimit) _undo.RemoveAt(0);
        Changed?.Invoke(change);
    }

    private static Step Pop(List<Step> stack)
    {
        var step = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return step;
    }
}
