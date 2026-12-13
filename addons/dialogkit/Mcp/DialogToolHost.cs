using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>
/// Runs MCP tools against one <see cref="DialogToolContext"/>. It lists the built-in tools plus extra ones, turns
/// exceptions into error results and keeps the simulation state (one <see cref="PreviewSimulator"/>) of the host.
/// Used by the stdio server, the editor bridge and the runtime bridge. Not thread-safe: call it from one thread.
/// </summary>
public sealed class DialogToolHost : IDisposable
{
    private readonly DialogToolContext _context;
    private readonly SimulationSession _simulation;
    private readonly Dictionary<string, IDialogMcpTool> _tools = new(StringComparer.Ordinal);

    /// <param name="context">Workspace, registry and optional editor and AI provider.</param>
    /// <param name="extraTools">Additional tools, e.g. from extensions.</param>
    /// <param name="contributors">Extensions that contribute tools through <see cref="IDialogMcpToolContributor"/>.</param>
    /// <exception cref="DialogException">Two tools have the same name.</exception>
    public DialogToolHost(DialogToolContext context, IEnumerable<IDialogMcpTool>? extraTools = null, IEnumerable<IDialogMcpToolContributor>? contributors = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _simulation = new SimulationSession(context.Registry, context.Ai);
        foreach (var tool in DialogToolCatalog.CreateDefault(_simulation)
                     .Concat(extraTools ?? Array.Empty<IDialogMcpTool>())
                     .Concat((contributors ?? Array.Empty<IDialogMcpToolContributor>()).SelectMany(c => c.GetTools())))
        {
            if (!_tools.TryAdd(tool.Name, tool)) throw new DialogException($"A tool named '{tool.Name}' is already registered.");
        }
    }

    /// <summary>The tools in MCP <c>tools/list</c> shape: name, description, inputSchema and annotations.readOnlyHint.</summary>
    public JsonArray ListTools() => new(_tools.Values.Select(t => (JsonNode?)new JsonObject
    {
        ["name"] = t.Name,
        ["description"] = t.Description,
        ["inputSchema"] = t.InputSchema.DeepClone(),
        ["annotations"] = new JsonObject { ["readOnlyHint"] = t.ReadOnly },
    }).ToArray());

    /// <summary>Runs a tool. User errors, bad arguments and unexpected failures all come back as error results, never as exceptions.</summary>
    public ToolResult Call(string name, JsonObject? arguments)
    {
        if (!_tools.TryGetValue(name, out var tool))
            return ToolResult.Error($"Unknown tool '{name}'.");
        try
        {
            return ToolResult.Success(tool.Invoke(arguments ?? new JsonObject(), _context));
        }
        catch (Exception e) when (e is DialogException or ArgumentException or InvalidOperationException or FormatException or JsonException or KeyNotFoundException)
        {
            return ToolResult.Error(e.Message);
        }
        catch (Exception e)
        {
            return ToolResult.Error($"{tool.Name} failed unexpectedly ({e.GetType().Name}): {e.Message}");
        }
    }

    public void Dispose() => _simulation.Dispose();
}
