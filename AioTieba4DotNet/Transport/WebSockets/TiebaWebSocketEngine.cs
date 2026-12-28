using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Threading.Channels;
using Google.Protobuf;

namespace AioTieba4DotNet.Transport.WebSockets;

internal sealed class TiebaWebSocketEngine(
    Func<Account?> accountProvider,
    TiebaWebSocketFrameCodec frameCodec,
    TiebaWebSocketHandshakeBuilder handshakeBuilder,
    ITiebaWebSocketConnectionFactory connectionFactory,
    TiebaWebSocketOptions options,
    ITiebaWebSocketDelayStrategy delayStrategy)
    : IDisposable
{
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly CancellationTokenSource _lifetimeSource = new();
    private readonly object _syncRoot = new();
    private TiebaWebSocketConnectionContext? _currentConnection;
    private bool _disposed;
    private int _reqIdCounter = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _lifetimeSource.Cancel();
        _lifetimeSource.Dispose();
        _connectLock.Dispose();

        if (TryGetCurrentConnection(out var connection))
        {
            lock (_syncRoot)
            {
                if (ReferenceEquals(_currentConnection, connection)) _currentConnection = null;
            }

            connection!.Router.FailPending(new TiebaWebSocketConnectionLostException(
                "The WebSocket engine was disposed before pending requests completed."));
            connection.Router.Complete();
            connection.LifetimeSource.Cancel();
            connection.Dispose();
        }
    }

    internal async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (TryGetOpenConnection(out _)) return;

        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (TryGetOpenConnection(out _)) return;

            if (TryGetCurrentConnection(out var staleConnection))
                await ShutdownConnectionAsync(staleConnection!, false, null,
                    CancellationToken.None);

            var connection = await OpenConnectionAsync(cancellationToken);
            SetCurrentConnection(connection);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    internal async Task SendAsync(WSReq req, CancellationToken cancellationToken = default)
    {
        var connection = await EnsureConnectedAsync(cancellationToken);
        var data = req.Payload?.Data?.ToByteArray() ?? [];
        var buffer = frameCodec.Pack(data, req.Cmd, req.ReqId, accountProvider());

        try
        {
            await connection.Connection.SendAsync(buffer, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (WebSocketException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket send failed for command {req.Cmd} before a response boundary was reached.",
                exception);
        }
        catch (IOException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket send failed for command {req.Cmd} before a response boundary was reached.",
                exception);
        }
        catch (ObjectDisposedException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket send failed for command {req.Cmd} before a response boundary was reached.",
                exception);
        }
        catch (InvalidOperationException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket send failed for command {req.Cmd} before a response boundary was reached.",
                exception);
        }
    }

    internal async Task<WSRes> SendAsync(int cmd, byte[] data, bool encrypt = true,
        CancellationToken cancellationToken = default)
    {
        var connection = await EnsureConnectedAsync(cancellationToken);
        return await SendTrackedAsync(connection, cmd, data, encrypt, cancellationToken);
    }

    internal async IAsyncEnumerable<WSRes> ListenAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var connection = await EnsureConnectedAsync(cancellationToken);
        await foreach (var response in connection.Router.ListenAsync(cancellationToken))
            yield return response;
    }

    internal async Task CloseAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!TryGetCurrentConnection(out var connection)) return;

        await ShutdownConnectionAsync(connection!, true, null, cancellationToken);
    }

    private async Task<TiebaWebSocketConnectionContext> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (TryGetOpenConnection(out var connection)) return connection!;
        await ConnectAsync(cancellationToken);
        if (TryGetOpenConnection(out connection)) return connection!;

        throw new TiebaWebSocketUnavailableException(
            "WebSocket transport was not available after the connection attempt finished.");
    }

    private async Task<TiebaWebSocketConnectionContext> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new TiebaWebSocketConnectionContext(connectionFactory.CreateConnection(),
            CancellationTokenSource.CreateLinkedTokenSource(_lifetimeSource.Token));
        SetCurrentConnection(connection);

        try
        {
            await connection.Connection.ConnectAsync(cancellationToken);
            connection.ListenTask = Task.Run(() => ListenLoopAsync(connection), CancellationToken.None);

            if (accountProvider() is { } account)
            {
                var handshakePayload = handshakeBuilder.Pack(account);
                await SendTrackedAsync(connection, 1001, handshakePayload, false, cancellationToken);
            }

            connection.HeartbeatTask = Task.Run(() => HeartbeatLoopAsync(connection), CancellationToken.None);
            return connection;
        }
        catch (OperationCanceledException)
        {
            await ShutdownConnectionAsync(connection, false, null, CancellationToken.None);
            throw;
        }
        catch (TiebaWebSocketConnectionLostException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
        catch (WebSocketException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
        catch (IOException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
        catch (ObjectDisposedException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
        catch (CryptographicException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
        catch (TiebaProtocolException exception)
        {
            throw await HandleUnavailableConnectionAsync(connection,
                "WebSocket connect/handshake failed before the request pipeline became available.", exception);
        }
    }

    private async Task<WSRes> SendTrackedAsync(TiebaWebSocketConnectionContext connection, int cmd, byte[] data,
        bool encrypt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var reqId = Interlocked.Increment(ref _reqIdCounter);
        var pending = connection.Router.RegisterPending(reqId);
        var buffer = frameCodec.Pack(data, cmd, reqId, accountProvider(), encrypt);
        using var registration =
            cancellationToken.Register(() => connection.Router.CancelPending(reqId, cancellationToken));

        try
        {
            await connection.Connection.SendAsync(buffer, cancellationToken);
            return await pending.Task;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            connection.Router.CancelPending(reqId, cancellationToken);
            throw;
        }
        catch (WebSocketException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket request {cmd} failed after transport selection; HTTP fallback is no longer safe.",
                exception);
        }
        catch (IOException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket request {cmd} failed after transport selection; HTTP fallback is no longer safe.",
                exception);
        }
        catch (ObjectDisposedException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket request {cmd} failed after transport selection; HTTP fallback is no longer safe.",
                exception);
        }
        catch (InvalidOperationException exception)
        {
            throw await HandleConnectionFailureAsync(connection,
                $"WebSocket request {cmd} failed after transport selection; HTTP fallback is no longer safe.",
                exception);
        }
    }

    private async Task ListenLoopAsync(TiebaWebSocketConnectionContext connection)
    {
        try
        {
            while (!connection.CancellationToken.IsCancellationRequested)
            {
                var rawFrame = await connection.Connection.ReceiveAsync(connection.CancellationToken);
                if (rawFrame == null)
                {
                    var failure = new TiebaWebSocketConnectionLostException(
                        "The WebSocket server closed the connection before the engine was explicitly closed.");
                    await ShutdownConnectionAsync(connection, false, failure, CancellationToken.None,
                        false);
                    return;
                }

                var (payload, cmd, reqId) = frameCodec.Parse(rawFrame, accountProvider());
                var response = new WSRes
                {
                    Cmd = cmd,
                    ReqId = reqId,
                    Payload = new WSRes.Types.Payload { Data = ByteString.CopyFrom(payload) }
                };

                if (!connection.Router.TryCompletePending(response))
                    await connection.Router.PublishAsync(response, connection.CancellationToken);
            }
        }
        catch (OperationCanceledException) when (connection.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (WebSocketException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
        catch (IOException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
        catch (ObjectDisposedException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
        catch (InvalidDataException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
        catch (ChannelClosedException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
        catch (InvalidOperationException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
        catch (CryptographicException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
        catch (TiebaProtocolException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket receive loop failed and the active connection was torn down.", exception,
                awaitListenTask: false);
        }
    }

    private async Task HeartbeatLoopAsync(TiebaWebSocketConnectionContext connection)
    {
        try
        {
            while (!connection.CancellationToken.IsCancellationRequested)
            {
                await delayStrategy.DelayAsync(options.HeartbeatInterval, connection.CancellationToken);
                var heartbeat = frameCodec.Pack([], 0, 0, accountProvider());
                await connection.Connection.SendAsync(heartbeat, connection.CancellationToken);
            }
        }
        catch (OperationCanceledException) when (connection.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (WebSocketException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket heartbeat loop failed and the active connection was torn down.", exception,
                awaitHeartbeatTask: false);
        }
        catch (IOException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket heartbeat loop failed and the active connection was torn down.", exception,
                awaitHeartbeatTask: false);
        }
        catch (ObjectDisposedException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket heartbeat loop failed and the active connection was torn down.", exception,
                awaitHeartbeatTask: false);
        }
        catch (InvalidOperationException exception)
        {
            await HandleConnectionFailureAsync(connection,
                "The WebSocket heartbeat loop failed and the active connection was torn down.", exception,
                awaitHeartbeatTask: false);
        }
    }

    private async Task ShutdownConnectionAsync(TiebaWebSocketConnectionContext connection, bool graceful,
        Exception? failure, CancellationToken cancellationToken, bool awaitListenTask = true,
        bool awaitHeartbeatTask = true)
    {
        if (!connection.TryBeginShutdown()) return;

        ClearCurrentConnection(connection);
        var propagateFailure = graceful;
        try
        {
            await connection.LifetimeSource.CancelAsync();
        }
        catch (Exception exception)
        {
            failure = CombineFailures(failure, exception);
            propagateFailure = true;
        }

        OperationCanceledException? cancellation = null;
        try
        {
            var closeStatus = graceful ? WebSocketCloseStatus.NormalClosure : WebSocketCloseStatus.InternalServerError;
            var description = graceful ? "Closing" : "Connection failure";
            await connection.Connection.CloseAsync(closeStatus, description, cancellationToken);
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            cancellation = exception;
        }
        catch (Exception exception)
        {
            failure = CombineFailures(failure, exception);
            if (exception is not (WebSocketException or IOException or InvalidOperationException))
                propagateFailure = true;
        }

        var listener = await ObserveAsync(connection.ListenTask, awaitListenTask).ConfigureAwait(false);
        var heartbeat = await ObserveAsync(connection.HeartbeatTask, awaitHeartbeatTask).ConfigureAwait(false);
        Exception? WithBackgroundFailures(Exception? first) => CombineFailures(CombineFailures(first, listener), heartbeat);

        // 关闭者的取消不属于请求和推送。只有终结失败时，才需向关闭者追加独立错误。
        var readersFailure = WithBackgroundFailures(failure);
        var callerFailure = cancellation == null
            ? readersFailure
            : WithBackgroundFailures(CombineFailures(cancellation, failure));
        var cleanupFailed = false;
        Finish(() => connection.Router.FailPending(readersFailure ?? new TiebaWebSocketConnectionLostException(
            "The WebSocket connection closed before pending requests completed.")));
        Finish(() => connection.Router.Complete(readersFailure));
        Finish(connection.Dispose);

        if (cancellation != null)
        {
            if (!cleanupFailed && cancellation.CancellationToken == cancellationToken)
                ExceptionDispatchInfo.Throw(cancellation);
            throw new OperationCanceledException(cancellation.Message, cleanupFailed ? callerFailure : cancellation,
                cancellationToken);
        }

        if (propagateFailure && callerFailure != null) ExceptionDispatchInfo.Throw(callerFailure);

        async Task<Exception?> ObserveAsync(Task? task, bool shouldAwait)
        {
            try
            {
                return await ObserveBackgroundTaskAsync(task, connection.CancellationToken, shouldAwait)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                propagateFailure = true;
                return exception;
            }
        }

        void Finish(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                callerFailure = CombineFailures(callerFailure, exception);
                cleanupFailed = true;
                propagateFailure = true;
            }
        }
    }

    internal static async Task<Exception?> ObserveBackgroundTaskAsync(Task? task, CancellationToken cancellationToken,
        bool shouldAwait)
    {
        if (!shouldAwait || task == null) return null;

        try
        {
            await task.ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (TiebaWebSocketConnectionLostException exception)
        {
            return exception;
        }
        catch (WebSocketException exception)
        {
            return exception;
        }
        catch (HttpRequestException exception)
        {
            return exception;
        }
        catch (IOException exception)
        {
            return exception;
        }
        catch (ObjectDisposedException exception)
        {
            return exception;
        }
        catch (InvalidDataException exception)
        {
            return exception;
        }
        catch (ChannelClosedException exception)
        {
            return exception;
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
        catch (CryptographicException exception)
        {
            return exception;
        }
        catch (TiebaProtocolException exception)
        {
            return exception;
        }
    }

    private async Task<TiebaWebSocketConnectionLostException> HandleConnectionFailureAsync(
        TiebaWebSocketConnectionContext connection,
        string message,
        Exception exception,
        bool awaitListenTask = true,
        bool awaitHeartbeatTask = true)
    {
        var failure = CreateConnectionLostException(message, exception);
        await ShutdownConnectionAsync(connection, false, failure, CancellationToken.None, awaitListenTask,
            awaitHeartbeatTask);
        return failure;
    }

    private async Task<TiebaWebSocketUnavailableException> HandleUnavailableConnectionAsync(
        TiebaWebSocketConnectionContext connection,
        string message,
        Exception exception)
    {
        await ShutdownConnectionAsync(connection, false, null, CancellationToken.None);
        return new TiebaWebSocketUnavailableException(message, exception);
    }

    private static Exception? CombineFailures(Exception? primary, Exception? secondary)
    {
        return primary switch
        {
            null => secondary,
            not null when secondary == null => primary,
            _ => new AggregateException(primary, secondary)
        };
    }

    private static TiebaWebSocketConnectionLostException CreateConnectionLostException(string message,
        Exception exception)
    {
        return exception as TiebaWebSocketConnectionLostException ?? new TiebaWebSocketConnectionLostException(message,
            exception);
    }

    private bool TryGetOpenConnection(out TiebaWebSocketConnectionContext? connection)
    {
        lock (_syncRoot)
        {
            connection = _currentConnection;
            return connection is { IsOpen: true };
        }
    }

    private bool TryGetCurrentConnection(out TiebaWebSocketConnectionContext? connection)
    {
        lock (_syncRoot)
        {
            connection = _currentConnection;
            return connection != null;
        }
    }

    private void SetCurrentConnection(TiebaWebSocketConnectionContext connection)
    {
        lock (_syncRoot)
        {
            _currentConnection = connection;
        }
    }

    private void ClearCurrentConnection(TiebaWebSocketConnectionContext connection)
    {
        lock (_syncRoot)
        {
            if (ReferenceEquals(_currentConnection, connection)) _currentConnection = null;
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
