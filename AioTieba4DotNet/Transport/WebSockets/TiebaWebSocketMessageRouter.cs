using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace AioTieba4DotNet.Transport.WebSockets;

internal sealed class TiebaWebSocketMessageRouter
{
    private readonly Dictionary<int, TaskCompletionSource<WSRes>> _pending = new();
    private readonly Channel<WSRes> _pushChannel = Channel.CreateUnbounded<WSRes>();
    private bool _stopped;

    internal bool TryStopAccepting()
    {
        lock (_pending)
        {
            if (_stopped) return false;
            _stopped = true;
            return true;
        }
    }

    internal (Task<WSRes> Task, CancellationTokenRegistration Registration) RegisterPending(int reqId,
        CancellationToken cancellationToken = default)
    {
        var pending = new TaskCompletionSource<WSRes>(TaskCreationOptions.RunContinuationsAsynchronously);
        // 先绑定取消，锁内再检查令牌。登记前已执行的回调不会丢失，锁内也无需等待回调退出。
        var registration = cancellationToken.Register(() => CancelPending(reqId, pending.Task, cancellationToken));
        try
        {
            lock (_pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_stopped)
                    throw new TiebaWebSocketConnectionLostException("The WebSocket connection is closing.");
                if (!_pending.TryAdd(reqId, pending))
                    throw new InvalidOperationException($"A pending WebSocket request with reqId {reqId} already exists.");
                return (pending.Task, registration);
            }
        }
        catch
        {
            registration.Dispose();
            throw;
        }
    }

    internal void CancelPending(int reqId, Task<WSRes> task, CancellationToken cancellationToken)
    {
        lock (_pending)
        {
            TakePending(reqId, task)?.TrySetCanceled(cancellationToken);
        }
    }

    internal bool TryRemovePending(int reqId, Task<WSRes> task)
    {
        lock (_pending) return TakePending(reqId, task) != null;
    }

    // 调用方持有路由锁。迟到的取消和发送故障不能移除复用同一序号的新请求。
    private TaskCompletionSource<WSRes>? TakePending(int reqId, Task<WSRes> task)
    {
        if (!_pending.TryGetValue(reqId, out var pending) || pending.Task != task) return null;
        _pending.Remove(reqId);
        return pending;
    }

    internal bool TryCompletePending(WSRes response)
    {
        if (response.ReqId == 0) return false;
        lock (_pending)
        {
            if (!_pending.Remove(response.ReqId, out var pending)) return false;
            pending.TrySetResult(response);
            return true;
        }
    }

    internal Task PublishAsync(WSRes response, CancellationToken cancellationToken)
    {
        return _pushChannel.Writer.WriteAsync(response, cancellationToken).AsTask();
    }

    internal void FailPending(Exception exception)
    {
        lock (_pending)
        {
            foreach (var pending in _pending.Values) pending.TrySetException(exception);
            _pending.Clear();
        }
    }

    internal void Complete(Exception? exception = null)
    {
        _pushChannel.Writer.TryComplete(exception);
    }

    internal async IAsyncEnumerable<WSRes> ListenAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        while (await _pushChannel.Reader.WaitToReadAsync(cancellationToken))
        {
            while (_pushChannel.Reader.TryRead(out var response))
            {
                yield return response;
            }
        }

        await _pushChannel.Reader.Completion.WaitAsync(cancellationToken);
    }
}
