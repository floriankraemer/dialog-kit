using System;
using System.Collections.Generic;
using System.Text;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Transport of the bridge protocol: a Godot <see cref="TcpServer"/> on 127.0.0.1 that serves one client at a time.
/// Each newline-terminated UTF-8 line is passed to the handler (typically <c>BridgeDispatcher.HandleLine</c>) and the
/// returned text is sent back followed by a newline. Call <see cref="Poll"/> every frame from the main thread; the
/// handler runs inside it, so it may touch the scene tree and the editor. A request line over
/// <see cref="MaxLineBytes"/> is answered with an error and the connection is closed. The server never binds any
/// address but 127.0.0.1. Extra connections while a client is attached are closed at once.
/// </summary>
public sealed class LineBridgeServer : IDisposable
{
    /// <summary>The only address the server binds.</summary>
    public const string Host = "127.0.0.1";

    /// <summary>Longest accepted request line in bytes (1 MiB).</summary>
    public const int MaxLineBytes = 1024 * 1024;

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Func<string, string> _handler;
    private TcpServer? _server;
    private StreamPeerTcp? _client;
    private readonly List<byte> _buffer = new();

    /// <param name="handler">Maps one request line to one response line (without line break).</param>
    public LineBridgeServer(Func<string, string> handler) => _handler = handler ?? throw new ArgumentNullException(nameof(handler));

    /// <summary>The port while listening, else 0.</summary>
    public int Port { get; private set; }

    /// <summary>True while the server accepts connections.</summary>
    public bool IsListening => _server is { } s && s.IsListening();

    /// <summary>True while a client is attached.</summary>
    public bool HasClient => _client is not null;

    /// <summary>Starts listening on 127.0.0.1:<paramref name="port"/>. Returns false (and listens on nothing) when the port is invalid or busy.</summary>
    public bool Start(int port)
    {
        Stop();
        if (port is < 1 or > 65535) return false;
        var server = new TcpServer();
        if (server.Listen((ushort)port, Host) != Error.Ok) return false;
        _server = server;
        Port = port;
        return true;
    }

    /// <summary>Stops listening and drops the client.</summary>
    public void Stop()
    {
        DropClient();
        _server?.Stop();
        _server = null;
        Port = 0;
    }

    /// <summary>Accepts a connection, reads requests and writes answers. Cheap when idle. Call from <c>_Process</c>.</summary>
    public void Poll()
    {
        if (_server is not { } server || !server.IsListening()) return;
        PollClient();
        while (server.IsConnectionAvailable())
        {
            var incoming = server.TakeConnection();
            if (incoming is null) break;
            if (_client is null)
            {
                _client = incoming;
                _buffer.Clear();
                PollClient();
            }
            else
            {
                incoming.DisconnectFromHost();
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => Stop();

    private void PollClient()
    {
        if (_client is not { } client) return;
        client.Poll();
        var status = client.GetStatus();
        if (status == StreamPeerTcp.Status.Connecting) return;
        if (status != StreamPeerTcp.Status.Connected) { DropClient(); return; }

        var available = client.GetAvailableBytes();
        if (available > 0)
        {
            var data = client.GetPartialData(available);
            if ((Error)data[0].AsInt32() == Error.Ok) _buffer.AddRange(data[1].AsByteArray());
        }
        // A lone disconnect shows up as a status change at the next poll; pending bytes are still processed first.
        ProcessBuffer();
    }

    private void ProcessBuffer()
    {
        while (_client is not null)
        {
            var newline = _buffer.IndexOf((byte)'\n');
            if (newline < 0)
            {
                if (_buffer.Count > MaxLineBytes) Reject();
                return;
            }
            if (newline > MaxLineBytes) { Reject(); return; }
            var line = Utf8.GetString(_buffer.GetRange(0, newline).ToArray()).TrimEnd('\r');
            _buffer.RemoveRange(0, newline + 1);
            if (line.Length == 0) continue;
            Send(Answer(line));
        }
    }

    private string Answer(string line)
    {
        try
        {
            return _handler(line).Replace("\r", "").Replace("\n", "");
        }
        catch (Exception e)
        {
            GD.PushWarning("DialogKit bridge handler failed: " + e.Message);
            return "{\"id\":null,\"ok\":false,\"error\":\"Bridge error: the request failed.\"}";
        }
    }

    private void Reject()
    {
        Send($"{{\"id\":null,\"ok\":false,\"error\":\"Request line is too long (limit {MaxLineBytes} bytes).\"}}");
        DropClient();
    }

    private void Send(string text)
    {
        if (_client is not { } client) return;
        if (client.PutData(Utf8.GetBytes(text + "\n")) != Error.Ok) DropClient();
    }

    private void DropClient()
    {
        _client?.DisconnectFromHost();
        _client = null;
        _buffer.Clear();
    }
}
