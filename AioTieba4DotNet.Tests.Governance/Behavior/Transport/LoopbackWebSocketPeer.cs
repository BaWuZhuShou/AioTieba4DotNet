#nullable enable
using System;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Transport.WebSockets;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

internal sealed class LoopbackWebSocketPeer : IDisposable
{
    private readonly HttpListener _listener = new();

    internal LoopbackWebSocketPeer()
    {
        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        Options = TiebaWebSocketOptions.Default with { Endpoint = new Uri($"ws://127.0.0.1:{port}/") };
        reservation.Stop();
        _listener.Start();
    }

    internal TiebaWebSocketOptions Options { get; }

    internal async Task<WebSocket> AcceptAsync(CancellationToken cancellationToken)
    {
        var context = await _listener.GetContextAsync().WaitAsync(cancellationToken);
        var accepted = await context.AcceptWebSocketAsync("chat").WaitAsync(cancellationToken);
        return accepted.WebSocket;
    }

    public void Dispose() => _listener.Close();
}
