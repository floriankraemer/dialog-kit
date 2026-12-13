using System;
using System.Text.Json.Nodes;

namespace DialogKit.Mcp;

/// <summary>An <see cref="IDialogMcpTool"/> defined by a delegate. Used by the built-in tool groups.</summary>
internal sealed class DelegateTool : IDialogMcpTool
{
    private readonly Func<ToolArgs, DialogToolContext, JsonNode?> _run;

    private DelegateTool(string name, string description, JsonObject schema, bool readOnly, Func<ToolArgs, DialogToolContext, JsonNode?> run)
    {
        Name = name;
        Description = description;
        InputSchema = schema;
        ReadOnly = readOnly;
        _run = run;
    }

    public string Name { get; }
    public string Description { get; }
    public JsonObject InputSchema { get; }
    public bool ReadOnly { get; }

    public JsonNode? Invoke(JsonObject arguments, DialogToolContext context) => _run(new ToolArgs(arguments), context);

    /// <summary>Creates a tool named <c>dialog_</c> + <paramref name="shortName"/>.</summary>
    public static IDialogMcpTool Define(string shortName, string description, JsonObject schema, bool readOnly, Func<ToolArgs, DialogToolContext, JsonNode?> run) =>
        new DelegateTool(DialogToolCatalog.Prefix + shortName, description, schema, readOnly, run);
}
