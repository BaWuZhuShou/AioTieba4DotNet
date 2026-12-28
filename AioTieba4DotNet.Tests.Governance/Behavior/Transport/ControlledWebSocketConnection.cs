#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using AioTieba4DotNet.Transport.WebSockets;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

internal sealed class ControlledWebSocketConnection(params byte[][] initialFrames)
    : ITiebaWebSocketConnection, ITiebaWebSocketConnectionFactory, ITiebaWebSocketDelayStrategy
{
    private const TaskCreationOptions Options = TaskCreationOptions.RunContinuationsAsynchronously;
    private readonly Queue<byte[]> _frames = new(initialFrames);
    private int _createCount;
    private int _connectCount;
    private int _sendCount;
    private int _closeCount;
    private int _disposeCount;
    private WebSocketState _state;

    internal TaskCompletionSource Sent { get; } = new(Options);
    internal TaskCompletionSource SecondSent { get; } = new(Options);
    internal TaskCompletionSource ReadingNextFrame { get; } = new(Options);
    internal Task SendCompletion { get; set; } = Task.CompletedTask;
    internal Action? OnReadState { get; set; }
    internal TaskCompletionSource Connecting { get; } = new(Options);
    internal Action? OnCreate { get; set; }
    internal Func<CancellationToken, Task>? OnConnect { get; init; }
    internal int LastRequestId { get; private set; }
    internal int LastCommand { get; private set; }
    internal byte[] LastFrame { get; private set; } = [];
    internal Channel<byte[]?> SubsequentFrames { get; } = Channel.CreateUnbounded<byte[]?>();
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
    internal int ConnectCount => Volatile.Read(ref _connectCount);
    internal int SendCount => Volatile.Read(ref _sendCount);
    internal int CloseCount => Volatile.Read(ref _closeCount);
    internal int DisposeCount => Volatile.Read(ref _disposeCount);
    public WebSocketState State
    {
        get
        {
            OnReadState?.Invoke();
            return _state;
        }
    }

    public ITiebaWebSocketConnection CreateConnection()
    {
        if (Interlocked.Increment(ref _createCount) != 1)
            throw new InvalidOperationException("This fixture supplies a single connection.");
        OnCreate?.Invoke();
        return this;
    }

    internal void Abort() => _state = WebSocketState.Aborted;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _connectCount);
        cancellationToken.ThrowIfCancellationRequested();
        Connecting.TrySetResult();
        if (OnConnect != null) await OnConnect(cancellationToken);
        _state = WebSocketState.Open;
    }

    public Task SendAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _sendCount);
        cancellationToken.ThrowIfCancellationRequested();
        LastCommand = BinaryPrimitives.ReadInt32BigEndian(buffer.Span[1..]);
        LastRequestId = BinaryPrimitives.ReadInt32BigEndian(buffer.Span[5..]);
        LastFrame = buffer.ToArray();
        if (!Sent.TrySetResult()) SecondSent.TrySetResult();
        return SendCompletion;
    }

    public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (_frames.TryDequeue(out var frame)) return Task.FromResult<byte[]?>(frame);

        ReceiveToken = cancellationToken;
        if (!Receiving.TrySetResult())
        {
            ReadingNextFrame.TrySetResult();
            return SubsequentFrames.Reader.ReadAsync(cancellationToken).AsTask();
        }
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
        _state = WebSocketState.Closed;
        Disposed.TrySetResult();
        if (DisposeFailure != null) throw DisposeFailure;
    }
}
