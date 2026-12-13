using System.Text.Json.Nodes;

namespace DialogKit.Mcp;

/// <summary>What the stdio server needs from the thing that actually runs tools.</summary>
public interface IMcpBackend
{
    /// <summary>Tools in MCP <c>tools/list</c> shape.</summary>
    JsonArray ListTools();

    /// <summary>Runs a tool. Failures are returned as error results.</summary>
    ToolResult CallTool(string name, JsonObject? arguments);
}
