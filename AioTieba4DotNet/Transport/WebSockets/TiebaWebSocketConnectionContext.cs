using System.Net.WebSockets;

namespace AioTieba4DotNet.Transport.WebSockets;

internal sealed class TiebaWebSocketConnectionContext(
    ITiebaWebSocketConnection connection,
    CancellationTokenSource lifetimeSource)
    : IDisposable
{
    internal ITiebaWebSocketConnection Connection { get; } = connection;

    internal CancellationTokenSource LifetimeSource { get; } = lifetimeSource;

    internal CancellationToken CancellationToken { get; } = lifetimeSource.Token;

    internal TiebaWebSocketMessageRouter Router { get; } = new();

    internal Task? ListenTask { get; set; }

    internal Task? HeartbeatTask { get; set; }

    internal bool IsOpen => Connection.State == WebSocketState.Open;

    public void Dispose()
    {
        LifetimeSource.Dispose();
        Connection.Dispose();
    }

    internal bool TryBeginShutdown()
    {
        return Router.TryStopAccepting();
    }
}
