using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Mcp;
using static DialogKit.GodotTests.BridgeTestIo;

namespace DialogKit.GodotTests;

public class TestLineBridgeServer
{
    public void Run(T t)
    {
        Ports(t);
        Protocol(t);
        OneClient(t);
        Limits(t);
        LoopbackOnly(t);
    }

    private static LineBridgeServer Make(out DialogToolHost host)
    {
        host = new DialogToolHost(new DialogToolContext { Workspace = new InMemoryWorkspace(), Registry = DialogExtensionRegistry.CreateWithBuiltins() });
        var dispatcher = new BridgeDispatcher(host);
        return new LineBridgeServer(dispatcher.HandleLine);
    }

    private static void Ports(T t)
    {
        t.Eq(BridgePort.Parse("4711"), 4711, "valid port");
        t.Eq(BridgePort.Parse(" 80 "), 80, "port is trimmed");
        t.Eq(BridgePort.Parse(null), 0, "unset is off");
        t.Eq(BridgePort.Parse("0"), 0, "0 is off");
        t.Eq(BridgePort.Parse("65536"), 0, "too large is off");
        t.Eq(BridgePort.Parse("-5"), 0, "negative is off");
        t.Eq(BridgePort.Parse("abc"), 0, "garbage is off");
        t.Eq(BridgePort.Resolve(name => name == BridgePort.EnvironmentVariable ? "1234" : null), 1234, "resolve reads the variable");
        t.Eq(BridgePort.Resolve(_ => null), 0, "resolve without variable is off");
    }

    private static void Protocol(T t)
    {
        using var server = Make(out var host);
        using var _ = host;
        t.Check(!server.IsListening && server.Port == 0, "not listening before Start");
        t.Check(!server.Start(0) && !server.Start(70000), "invalid ports are refused");
        var port = FreePort();
        t.Check(server.Start(port), "starts on a free port");
        t.Check(server.IsListening && server.Port == port, "listening on the port");

        using var busy = Make(out var host2);
        using var __ = host2;
        t.Check(!busy.Start(port) && !busy.IsListening, "a busy port is reported, not thrown");

        var tools = Call(port, "list_tools", null, server.Poll);
        t.Check(tools.Ok && tools.Result is JsonArray { Count: > 20 }, "list_tools over TCP");
        var content = Data(Call(port, "dialog_list_content", new JsonObject { ["kind"] = "dialog" }, server.Poll));
        t.Check(content?["dialogs"] is JsonArray, "tool call over TCP");
        var bad = Call(port, "dialog_get_dialog", new JsonObject { ["id"] = "missing" }, server.Poll);
        t.Check(bad.Ok && bad.Result?["isError"]?.GetValue<bool>() == true, "a failing tool still answers ok");

        server.Stop();
        t.Check(!server.IsListening && server.Port == 0, "stopped");
    }

    private static void OneClient(T t)
    {
        using var server = Make(out var host);
        using var _ = host;
        var port = FreePort();
        server.Start(port);
        using var first = Connect(port);
        var reply = Exchange(first, "{\"id\":1,\"method\":\"list_tools\"}\n", server.Poll);
        t.Check(reply is not null && reply.Contains("\"ok\":true"), "first client is served");
        t.Check(server.HasClient, "first client holds the slot");

        using var second = Connect(port);
        t.Check(IsClosedByPeer(second, server.Poll), "a second client is closed");
        var again = Exchange(first, "{\"id\":2,\"method\":\"list_tools\"}\n", server.Poll);
        t.Check(again is not null && again.Contains("\"id\":2"), "the first client is still served");

        first.Close();
        // The slot frees once the server notices the disconnect; the pure client reconnects per request.
        var next = Call(port, "list_tools", null, server.Poll);
        t.Check(next.Ok, "a new client is served after the first left");

        var pipelined = Connect(port);
        var both = Exchange(pipelined, "{\"id\":7,\"method\":\"list_tools\"}\n", server.Poll);
        t.Check(both is not null && both.Contains("\"id\":7"), "a later client is served too");
        pipelined.Close();
    }

    private static void Limits(T t)
    {
        using var server = Make(out var host);
        using var _ = host;
        var port = FreePort();
        server.Start(port);

        using var garbage = Connect(port);
        var notJson = Exchange(garbage, "this is not json\n", server.Poll);
        t.Check(notJson is not null && notJson.Contains("\"ok\":false"), "garbage is answered with an error");
        var still = Exchange(garbage, "{\"id\":3,\"method\":\"list_tools\"}\n", server.Poll);
        t.Check(still is not null && still.Contains("\"id\":3"), "the connection survives a bad line");
        garbage.Close();

        using var big = Connect(port);
        var reply = Exchange(big, new string('a', LineBridgeServer.MaxLineBytes + 1), server.Poll);
        t.Check(reply is not null && reply.Contains("too long"), "an oversize line is rejected with a message");
        t.Check(IsClosedByPeer(big, server.Poll), "and the connection is closed");
        t.Check(!server.HasClient, "the slot is free again");
    }

    private static void LoopbackOnly(T t)
    {
        using var server = Make(out var host);
        using var _ = host;
        var port = FreePort();
        server.Start(port);
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
            .ToList();
        if (addresses.Count == 0)
        {
            t.Check(true, "no non-loopback address; loopback-only check skipped");
            return;
        }
        foreach (var address in addresses)
        {
            var attempt = Task.Run(() =>
            {
                using var c = new TcpClient();
                var connect = c.ConnectAsync(address, port);
                return connect.Wait(TimeSpan.FromSeconds(3)) && c.Connected;
            });
            bool connected;
            try { connected = Await(attempt, server.Poll); }
            catch (AggregateException) { connected = false; }
            t.Check(!connected, $"{address} cannot reach the bridge");
        }
    }
}
