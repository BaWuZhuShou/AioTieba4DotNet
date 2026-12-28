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
    private readonly object _syncRoot = new();
    private TiebaWebSocketConnectionContext? _currentConnection;
    private volatile bool _disposed;
    private int _connectUsers;
    private int _reqIdCounter = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public void Dispose()
    {
        TiebaWebSocketConnectionContext? connection;
        lock (_syncRoot)
        {
            if (_disposed) return;
            _disposed = true;
            if (_connectUsers == 0) _connectLock.Dispose();
            connection = _currentConnection;
            if (connection == null || !TryDetach(connection)) return;
        }

        Exception? cancellationFailure = null;
        try
        {
            connection.LifetimeSource.Cancel();
        }
        catch (Exception exception)
        {
            cancellationFailure = exception;
        }

        var (failure, _) = FinishConnection(connection, null, cancellationFailure,
            "The WebSocket engine was disposed before pending requests completed.");
        if (failure != null) ExceptionDispatchInfo.Throw(failure);
    }

    internal async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (TryGetOpenConnection(out _)) return;

        lock (_syncRoot)
        {
            ThrowIfDisposed();
            _connectUsers++;
        }

        var acquired = false;
        try
        {
            await _connectLock.WaitAsync(cancellationToken);
            acquired = true;
            var disposed = _disposed;
            if (disposed) cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(disposed, this);
            if (TryGetOpenConnection(out _)) return;

            if (TryGetCurrentConnection(out var staleConnection))
                await ShutdownConnectionAsync(staleConnection!, false, null,
                    CancellationToken.None);

            await OpenConnectionAsync(cancellationToken);
        }
        finally
        {
            if (acquired) _connectLock.Release();
            lock (_syncRoot)
            {
                // 排队者和持有者都退出后才能释放信号量。
                if (--_connectUsers == 0 && _disposed) _connectLock.Dispose();
            }
        }
    }

    internal async Task SendAsync(WSReq req, CancellationToken cancellationToken = default)
    {
        var connection = await EnsureConnectedAsync(cancellationToken);
        var data = req.Payload?.Data.ToByteArray() ?? [];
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

    private async Task OpenConnectionAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var connection = new TiebaWebSocketConnectionContext(connectionFactory.CreateConnection(), new());
        if (!TryPublish(connection))
        {
            connection.Dispose();
            throw new ObjectDisposedException(nameof(TiebaWebSocketEngine));
        }

        OperationCanceledException cancellation;
        try
        {
            await ConnectSocketAsync(connection, cancellationToken);
            lock (_syncRoot)
            {
                EnsureCurrent(connection);
                connection.ListenTask = Task.Run(() => ListenLoopAsync(connection), CancellationToken.None);
            }

            if (accountProvider() is { } account)
            {
                var handshakePayload = handshakeBuilder.Pack(account);
                await SendTrackedAsync(connection, 1001, handshakePayload, false, cancellationToken);
            }

            lock (_syncRoot)
            {
                EnsureCurrent(connection);
                connection.HeartbeatTask = Task.Run(() => HeartbeatLoopAsync(connection), CancellationToken.None);
            }

            return;
        }
        catch (OperationCanceledException exception)
        {
            cancellation = exception;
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
        catch (InvalidOperationException exception) when (exception is not ObjectDisposedException || !_disposed)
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

        await ShutdownConnectionAsync(connection, false, null, CancellationToken.None);
        ExceptionDispatchInfo.Throw(cancellation);
    }

    private void EnsureCurrent(TiebaWebSocketConnectionContext connection)
    {
        ThrowIfDisposed();
        if (!ReferenceEquals(_currentConnection, connection))
            throw new TiebaWebSocketConnectionLostException("The WebSocket was closed while connecting.");
    }

    private async Task ConnectSocketAsync(TiebaWebSocketConnectionContext connection, CancellationToken caller)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller, connection.CancellationToken);
        try
        {
            await connection.Connection.ConnectAsync(linked.Token);
        }
        catch (OperationCanceledException exception) when (caller.IsCancellationRequested)
        {
            throw new OperationCanceledException(exception.Message, exception, caller);
        }
        catch (OperationCanceledException exception) when (connection.CancellationToken.IsCancellationRequested)
        {
            ThrowIfDisposed();
            throw new TiebaWebSocketConnectionLostException("The WebSocket was closed while connecting.", exception);
        }
    }

    private async Task<WSRes> SendTrackedAsync(TiebaWebSocketConnectionContext connection, int cmd, byte[] data,
        bool encrypt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var reqId = Interlocked.Increment(ref _reqIdCounter);
        var buffer = frameCodec.Pack(data, cmd, reqId, accountProvider(), encrypt);
        var pending = connection.Router.RegisterPending(reqId, cancellationToken);
        using var registration = pending.Registration;

        try
        {
            await connection.Connection.SendAsync(buffer, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            connection.Router.CancelPending(reqId, pending.Task, cancellationToken);
        }
        catch (Exception exception) when (exception is WebSocketException or IOException or InvalidOperationException)
        {
            var failure = new TiebaWebSocketConnectionLostException(
                $"WebSocket request {cmd} failed after transport selection; HTTP fallback is no longer safe.", exception);
            try
            {
                await ShutdownConnectionAsync(connection, false, failure, CancellationToken.None);
            }
            catch (Exception) when (pending.Task.IsCompletedSuccessfully || pending.Task.IsCanceled)
            {
                // 自己负责清理时，清理错误也不能改写先到的回复或个人取消。
                return await pending.Task;
            }
            catch
            {
                // 关闭方已向请求发布故障，外层仍需传播包含清理错误的完整异常。
                _ = pending.Task.Exception;
                throw;
            }

            // 其他关闭方若仍在等待后台任务，当前发送失败不能再等它结算。
            if (connection.Router.TryRemovePending(reqId, pending.Task)) throw failure;
        }
        catch
        {
            // 发送先失败则撤销登记并保留原异常，否则读取路由已发布的结果。
            if (connection.Router.TryRemovePending(reqId, pending.Task)) throw;
        }

        try
        {
            return await pending.Task;
        }
        catch (Exception exception) when (exception is WebSocketException or IOException or InvalidOperationException)
        {
            // 路由器的故障由关闭方发布，保持既有发送边界的异常映射。
            throw new TiebaWebSocketConnectionLostException(
                $"WebSocket request {cmd} failed after transport selection; HTTP fallback is no longer safe.", exception);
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
        lock (_syncRoot)
        {
            if (!TryDetach(connection)) return;
        }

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
        var beforeCleanup = cancellation == null
            ? readersFailure
            : WithBackgroundFailures(CombineFailures(cancellation, failure));
        var (callerFailure, cleanupFailed) = FinishConnection(connection, readersFailure, beforeCleanup,
            "The WebSocket connection closed before pending requests completed.");

        if (cancellation != null)
        {
            if (!cleanupFailed && cancellation.CancellationToken == cancellationToken)
                ExceptionDispatchInfo.Throw(cancellation);
            throw new OperationCanceledException(cancellation.Message, cleanupFailed ? callerFailure : cancellation,
                cancellationToken);
        }

        if ((propagateFailure || cleanupFailed) && callerFailure != null) ExceptionDispatchInfo.Throw(callerFailure);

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
    }

    private static (Exception? Failure, bool CleanupFailed) FinishConnection(TiebaWebSocketConnectionContext connection,
        Exception? readersFailure, Exception? callerFailure, string disconnectMessage)
    {
        var cleanupFailed = false;
        Finish(() => connection.Router.FailPending(readersFailure ??
            new TiebaWebSocketConnectionLostException(disconnectMessage)), ref callerFailure, ref cleanupFailed);
        Finish(() => connection.Router.Complete(readersFailure), ref callerFailure, ref cleanupFailed);
        Finish(connection.Dispose, ref callerFailure, ref cleanupFailed);
        return (callerFailure, cleanupFailed);
    }

    private static void Finish(Action action, ref Exception? callerFailure, ref bool cleanupFailed)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            callerFailure = CombineFailures(callerFailure, exception);
            cleanupFailed = true;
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
        var failure = new TiebaWebSocketConnectionLostException(message, exception);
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

    private bool TryGetOpenConnection(out TiebaWebSocketConnectionContext? connection)
    {
        if (!TryGetCurrentConnection(out connection) || !connection!.IsOpen) return false;
        lock (_syncRoot)
        {
            return ReferenceEquals(_currentConnection, connection);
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

    private bool TryPublish(TiebaWebSocketConnectionContext connection)
    {
        lock (_syncRoot)
        {
            if (_disposed) return false;
            _currentConnection = connection;
            return true;
        }
    }

    // 调用方持有 _syncRoot，停止登记和摘除必须先于任何取消回调。
    private bool TryDetach(TiebaWebSocketConnectionContext connection)
    {
        // 只有当前连接还未停止登记。旧连接的迟到故障不能摘除替代它的新连接。
        if (!ReferenceEquals(_currentConnection, connection)) return false;
        var owner = connection.TryBeginShutdown();
        _currentConnection = null;
        return owner;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
