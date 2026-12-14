using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>The built-in MCP tools. This is the single source of truth for names, descriptions and argument schemas.</summary>
public static class DialogToolCatalog
{
    /// <summary>Every tool name starts with this prefix.</summary>
    public const string Prefix = "dialog_";

    /// <summary>
    /// Creates the built-in tools. Simulation and AI tools share <paramref name="simulation"/>; pass the session of the host
    /// that will call them. Without one the tools get a private session (enough for listing them).
    /// </summary>
    public static IReadOnlyList<IDialogMcpTool> CreateDefault(SimulationSession? simulation = null)
    {
        var session = simulation ?? new SimulationSession(DialogExtensionRegistry.CreateWithBuiltins());
        var tools = new List<IDialogMcpTool>();
        tools.AddRange(ContentTools.Create());
        tools.AddRange(GraphEditTools.Create());
        tools.AddRange(IntrospectionTools.Create());
        tools.AddRange(new SimulationTools(session).Create());
        tools.AddRange(LocalizationTools.Create());
        tools.AddRange(VoiceTools.Create());
        tools.AddRange(new AiTools(session).Create());
        tools.AddRange(EditorTools.Create());
        return tools;
    }
}
