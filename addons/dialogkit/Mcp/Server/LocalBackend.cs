using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>Runs the tools in this process on a content workspace. No editor tools: there is no editor.</summary>
public sealed class LocalBackend : IMcpBackend
{
    private readonly DialogToolHost _host;

    /// <param name="workspace">Where the content files live.</param>
    /// <param name="ai">Optional AI provider for the AI tools and AI lines in simulations.</param>
    public LocalBackend(IDialogWorkspace workspace, IDialogAiProvider? ai = null)
        : this(new DialogToolHost(new DialogToolContext
        {
            Workspace = workspace,
            Registry = DialogExtensionRegistry.CreateWithBuiltins(),
            Ai = ai,
        }))
    {
    }

    /// <summary>Uses a prepared host, e.g. one with extension tools.</summary>
    public LocalBackend(DialogToolHost host) => _host = host;

    public JsonArray ListTools() => _host.ListTools();

    public ToolResult CallTool(string name, JsonObject? arguments) => _host.Call(name, arguments);
}
