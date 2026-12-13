using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace DialogKit.Mcp;

/// <summary>Reply of the bridge: <paramref name="Ok"/> false means the request was rejected (<paramref name="Error"/>).</summary>
public sealed record BridgeResponse(bool Ok, JsonNode? Result, string? Error);

/// <summary>The bridge cannot be reached or answered nonsense.</summary>
public sealed class BridgeUnavailableException : Exception
{
    public BridgeUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Sends requests to an editor bridge. Implemented by <see cref="BridgeClient"/>; fake it in tests.</summary>
public interface IBridgeClient
{
    /// <exception cref="BridgeUnavailableException">Connection failed, timed out or the reply was not a bridge response.</exception>
    BridgeResponse Send(string method, JsonObject? parameters);
}

/// <summary>
/// Client of the newline-delimited JSON bridge protocol (see <see cref="BridgeDispatcher"/>). Connects to 127.0.0.1 for
/// every request, so a restarted editor is picked up without extra handling.
/// </summary>
public sealed class BridgeClient : IBridgeClient
{
    /// <summary>The bridge only ever listens on loopback.</summary>
    public const string Host = "127.0.0.1";

    private const int MaxResponseBytes = 16 * 1024 * 1024;
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(90);
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Func<Stream> _connect;
    private int _nextId;

    /// <param name="port">Bridge port on 127.0.0.1.</param>
    /// <param name="timeout">Limit for connecting and for each read or write. Default 90 s (AI calls are slow).</param>
    public BridgeClient(int port, TimeSpan? timeout = null)
    {
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), "The port must be between 1 and 65535.");
        var limit = timeout ?? DefaultTimeout;
        _connect = () => ConnectTcp(port, limit);
    }

    /// <summary>Uses <paramref name="connect"/> to open a fresh duplex stream per request (tests, other transports).</summary>
    public BridgeClient(Func<Stream> connect) => _connect = connect ?? throw new ArgumentNullException(nameof(connect));

    public BridgeResponse Send(string method, JsonObject? parameters)
    {
        var request = new JsonObject { ["id"] = Interlocked.Increment(ref _nextId), ["method"] = method };
        if (parameters is not null) request["params"] = parameters.DeepClone();
        var bytes = Utf8.GetBytes(request.ToJsonString() + "\n");

        try
        {
            using var stream = _connect();
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
            var line = ReadLine(stream) ?? throw new BridgeUnavailableException("The bridge closed the connection without an answer.");
            return Parse(line);
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            throw new BridgeUnavailableException("Cannot talk to the bridge: " + e.Message, e);
        }
    }

    private static BridgeResponse Parse(string line)
    {
        try
        {
            if (JsonNode.Parse(line) is JsonObject o && o["ok"] is JsonValue ok && ok.TryGetValue<bool>(out var success))
                return new BridgeResponse(success, o["result"]?.DeepClone(), o["error"]?.GetValue<string>());
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // falls through to the error below
        }
        throw new BridgeUnavailableException("The bridge sent something that is not a bridge response.");
    }

    private static string? ReadLine(Stream stream)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[4096];
        // Bytes are read in chunks; anything after the newline is dropped because one request gets one response.
        while (true)
        {
            var read = stream.Read(chunk, 0, chunk.Length);
            if (read == 0) return buffer.Length == 0 ? null : Utf8.GetString(buffer.ToArray());
            var newline = Array.IndexOf(chunk, (byte)'\n', 0, read);
            buffer.Write(chunk, 0, newline >= 0 ? newline : read);
            if (newline >= 0) return Utf8.GetString(buffer.ToArray());
            if (buffer.Length > MaxResponseBytes) throw new BridgeUnavailableException("The bridge answer is too large.");
        }
    }

    private static Stream ConnectTcp(int port, TimeSpan timeout)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
        {
            ReceiveTimeout = (int)timeout.TotalMilliseconds,
            SendTimeout = (int)timeout.TotalMilliseconds,
        };
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), cts.Token).AsTask().GetAwaiter().GetResult();
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
