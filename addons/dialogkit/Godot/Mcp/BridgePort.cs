using System;
using System.Globalization;

namespace DialogKit.GodotAdapters;

/// <summary>Finds the port a bridge should listen on. Bridges are off unless a port is configured.</summary>
public static class BridgePort
{
    /// <summary>Environment variable holding the bridge port (1..65535).</summary>
    public const string EnvironmentVariable = "DIALOGKIT_MCP_PORT";

    /// <summary>Port that means "bridge off".</summary>
    public const int Off = 0;

    /// <summary>The port from <see cref="EnvironmentVariable"/>, or 0 when it is unset or invalid.</summary>
    public static int Resolve() => Resolve(Environment.GetEnvironmentVariable);

    /// <summary>Same as <see cref="Resolve()"/> with an injectable environment lookup.</summary>
    public static int Resolve(Func<string, string?> getEnv) => Parse(getEnv(EnvironmentVariable));

    /// <summary>Parses a port. Anything that is not an integer from 1 to 65535 gives 0 (off).</summary>
    public static int Parse(string? text) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535 ? port : Off;
}
