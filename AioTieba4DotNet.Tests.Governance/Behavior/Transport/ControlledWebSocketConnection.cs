#nullable enable
using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Transport.WebSockets;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

internal sealed class ControlledWebSocketConnection(params byte[][] initialFrames)
    : ITiebaWebSocketConnection, ITiebaWebSocketConnectionFactory, ITiebaWebSocketDelayStrategy
{
    private const TaskCreationOptions Options = TaskCreationOptions.RunContinuationsAsynchronously;
    private readonly Queue<byte[]> _frames = new(initialFrames);
    private int _createCount;
    private int _sendCount;
    private int _closeCount;
    private int _disposeCount;

    internal TaskCompletionSource Sent { get; } = new(Options);
    internal TaskCompletionSource Receiving { get; } = new(Options);
    internal TaskCompletionSource Delaying { get; } = new(Options);
    internal TaskCompletionSource<WebSocketCloseStatus> Closing { get; } = new(Options);
    internal TaskCompletionSource Disposed { get; } = new(Options);
    internal TaskCompletionSource<byte[]?> Receive { get; } = new(Options);
    internal TaskCompletionSource Heartbeat { get; } = new(Options);
    internal TaskCompletionSource Close { get; } = new(Options);
    internal TaskCompletionSource<Exception?> CloseCompleted { get; } = new(Options);
    internal CancellationToken ReceiveToken { get; private set; }
    internal Exception? DisposeFailure { get; set; }
    internal bool HoldBackgroundTasks { get; init; }
    internal int CreateCount => Volatile.Read(ref _createCount);
    internal int SendCount => Volatile.Read(ref _sendCount);
    internal int CloseCount => Volatile.Read(ref _closeCount);
    internal int DisposeCount => Volatile.Read(ref _disposeCount);
    public WebSocketState State { get; private set; }

    public ITiebaWebSocketConnection CreateConnection()
    {
        if (Interlocked.Increment(ref _createCount) != 1)
            throw new InvalidOperationException("This fixture supplies a single connection.");
        return this;
    }

    public Task ConnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        State = WebSocketState.Open;
        return Task.CompletedTask;
    }

    public Task SendAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _sendCount);
        cancellationToken.ThrowIfCancellationRequested();
        Sent.TrySetResult();
        return Task.CompletedTask;
    }

    public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (_frames.TryDequeue(out var frame)) return Task.FromResult<byte[]?>(frame);

        ReceiveToken = cancellationToken;
        Receiving.TrySetResult();
        return HoldBackgroundTasks ? Receive.Task : Receive.Task.WaitAsync(cancellationToken);
    }

    public Task DelayAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        Delaying.TrySetResult();
        return HoldBackgroundTasks ? Heartbeat.Task : Heartbeat.Task.WaitAsync(cancellationToken);
    }

    public async Task CloseAsync(WebSocketCloseStatus closeStatus, string statusDescription,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _closeCount);
        Closing.TrySetResult(closeStatus);
        try
        {
            await Close.Task.WaitAsync(cancellationToken);
            CloseCompleted.TrySetResult(null);
        }
        catch (Exception exception)
        {
            CloseCompleted.TrySetResult(exception);
            throw;
        }
    }

    public void Dispose()
    {
        Interlocked.Increment(ref _disposeCount);
        State = WebSocketState.Closed;
        Disposed.TrySetResult();
        if (DisposeFailure != null) throw DisposeFailure;
    }
}
