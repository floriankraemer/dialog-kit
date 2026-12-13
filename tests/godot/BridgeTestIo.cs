using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using DialogKit.Mcp;

namespace DialogKit.GodotTests;

/// <summary>Helpers for talking to a bridge from a test: the server is pumped on the test thread while a task does the I/O.</summary>
internal static class BridgeTestIo
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>A loopback port that was free a moment ago.</summary>
    public static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    /// <summary>Pumps <paramref name="poll"/> until <paramref name="task"/> finishes or the timeout passes.</summary>
    public static TR Await<TR>(Task<TR> task, Action poll)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            poll();
            System.Threading.Thread.Sleep(2);
        }
        if (!task.IsCompleted) throw new TimeoutException("The bridge did not answer in time.");
        return task.GetAwaiter().GetResult();
    }

    /// <summary>Sends one request with the pure <see cref="BridgeClient"/> while pumping the server.</summary>
    public static BridgeResponse Call(int port, string method, JsonObject? args, Action poll) =>
        Await(Task.Run(() => new BridgeClient(port, TimeSpan.FromSeconds(10)).Send(method, args)), poll);

    /// <summary>The data of a tool call answer (<c>result.data</c>) or throws when the call failed.</summary>
    public static JsonNode? Data(BridgeResponse r)
    {
        if (!r.Ok) throw new InvalidOperationException("Bridge error: " + r.Error);
        if (r.Result?["isError"]?.GetValue<bool>() == true) throw new InvalidOperationException("Tool error: " + r.Result["text"]);
        return r.Result?["data"];
    }

    public static TcpClient Connect(int port)
    {
        var c = new TcpClient();
        c.Connect(IPAddress.Loopback, port);
        c.GetStream().ReadTimeout = 10000;
        return c;
    }

    /// <summary>Writes <paramref name="text"/> and reads one answer line; null when the peer closed without one.</summary>
    public static string? Exchange(TcpClient client, string text, Action poll)
    {
        var task = Task.Run(() =>
        {
            try
            {
                var stream = client.GetStream();
                var bytes = new UTF8Encoding(false).GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
                return ReadLine(stream);
            }
            catch (IOException)
            {
                return null;
            }
        });
        return Await(task, poll);
    }

    /// <summary>Waits until the peer closes the connection (true) or sends data / times out (false).</summary>
    public static bool IsClosedByPeer(TcpClient client, Action poll)
    {
        var task = Task.Run(() =>
        {
            try { return client.GetStream().ReadByte() < 0; }
            catch (IOException) { return true; }
        });
        return Await(task, poll);
    }

    private static string? ReadLine(NetworkStream stream)
    {
        var sb = new StringBuilder();
        while (true)
        {
            var b = stream.ReadByte();
            if (b < 0) return sb.Length == 0 ? null : sb.ToString();
            if (b == '\n') return sb.ToString();
            sb.Append((char)b);
        }
    }
}
