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

    internal TaskCompletionSource<WSRes> RegisterPending(int reqId)
    {
        lock (_pending)
        {
            if (_stopped)
                throw new TiebaWebSocketConnectionLostException("The WebSocket connection is closing.");

            var tcs = new TaskCompletionSource<WSRes>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_pending.TryAdd(reqId, tcs))
                throw new InvalidOperationException($"A pending WebSocket request with reqId {reqId} already exists.");
            return tcs;
        }
    }

    internal void CancelPending(int reqId, CancellationToken cancellationToken)
    {
        lock (_pending)
        {
            if (_pending.Remove(reqId, out var pending)) pending.TrySetCanceled(cancellationToken);
        }
    }

    internal bool TryRemovePending(int reqId, out TaskCompletionSource<WSRes>? pending)
    {
        lock (_pending) return _pending.Remove(reqId, out pending);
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
