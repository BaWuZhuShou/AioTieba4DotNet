using System.Net.WebSockets;

namespace AioTieba4DotNet.Transport.WebSockets;

internal interface ITiebaWebSocketConnection : IDisposable
{
    WebSocketState State { get; }

    Task ConnectAsync(CancellationToken cancellationToken);

    Task SendAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken);

    Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken);

    Task CloseAsync(WebSocketCloseStatus closeStatus, string statusDescription, CancellationToken cancellationToken);
}

internal interface ITiebaWebSocketConnectionFactory
{
    ITiebaWebSocketConnection CreateConnection();
}

internal sealed class ClientWebSocketConnectionFactory(TiebaWebSocketOptions options) : ITiebaWebSocketConnectionFactory
{
    public ITiebaWebSocketConnection CreateConnection()
    {
        return new ClientWebSocketConnection(options);
    }
}

internal sealed class ClientWebSocketConnection(TiebaWebSocketOptions options) : ITiebaWebSocketConnection
{
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _stopSending = new();
    private readonly ClientWebSocket _socket = new();
    private bool _disposed;
    private int _sendUsers = 1; // 适配器本身也持有一份，直至取消回调执行完毕。

    public WebSocketState State => _socket.State;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        _socket.Options.AddSubProtocol(TiebaWebSocketOptions.SubProtocol);
        _socket.Options.SetRequestHeader(TiebaWebSocketOptions.ExtensionsHeaderName,
            TiebaWebSocketOptions.ExtensionsHeaderValue);
        _socket.Options.SetRequestHeader(TiebaWebSocketOptions.AcceptEncodingHeaderName,
            TiebaWebSocketOptions.AcceptEncodingHeaderValue);

        await _socket.ConnectAsync(options.Endpoint, options.HttpInvoker, cancellationToken);
    }

    public async Task SendAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        lock (_sendLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _sendUsers++;
        }

        var acquired = false;
        try
        {
            await WaitForSendAsync(cancellationToken);
            acquired = true;
            await _socket.SendAsync(buffer, WebSocketMessageType.Binary, true, cancellationToken);
        }
        finally
        {
            if (acquired) _sendLock.Release();
            ReleaseSendUser();
        }
    }

    private async Task WaitForSendAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stopSending.Token);
        try
        {
            await _sendLock.WaitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ObjectDisposedException(nameof(ClientWebSocketConnection));
        }
    }

    private void ReleaseSendUser()
    {
        lock (_sendLock)
        {
            if (--_sendUsers != 0) return;
            _sendLock.Dispose();
            _stopSending.Dispose();
        }
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            var buffer = new byte[4096];
            result = await _socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
                return null;
            }

            await ms.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken);
        } while (!result.EndOfMessage);

        return ms.ToArray();
    }

    public async Task CloseAsync(WebSocketCloseStatus closeStatus, string statusDescription,
        CancellationToken cancellationToken)
    {
        if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            await _socket.CloseAsync(closeStatus, statusDescription, cancellationToken);
    }

    public void Dispose()
    {
        lock (_sendLock)
        {
            if (_disposed) return;
            _disposed = true;
        }

        try
        {
            _stopSending.Cancel();
        }
        finally
        {
            ReleaseSendUser();
            _socket.Dispose();
        }
    }
}
