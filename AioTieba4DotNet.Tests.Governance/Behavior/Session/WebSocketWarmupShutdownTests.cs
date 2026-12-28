#nullable enable
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Behavior.Transport;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using AioTieba4DotNet.Transport.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Session;

[TestClass]
public sealed class WebSocketWarmupShutdownTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DisposeEndsConnectingAndQueuedWarmupsWithoutReconnecting(bool disposeFails)
    {
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { OnConnect = token => blocked.Task.WaitAsync(Deadline, token) };
        using var fixture = new WarmupFixture(connection);
        using var caller = new CancellationTokenSource();
        var before = fixture.Session.CurrentState;
        var opening = fixture.Client.InitWebSocketAsync();
        await connection.Connecting.Task.WaitAsync(Deadline);
        var first = fixture.Client.InitWebSocketAsync();
        var cancelled = fixture.Client.InitWebSocketAsync(caller.Token);
        var last = fixture.Client.InitWebSocketAsync();
        Assert.IsFalse(cancelled.IsCompleted);
        caller.Cancel();
        await AssertCancelledAsync(cancelled, caller.Token);
        Assert.IsFalse(opening.IsCompleted);
        Assert.IsFalse(first.IsCompleted);
        Assert.IsFalse(last.IsCompleted);
        Assert.AreEqual(TiebaSessionResourceState.Initializing, fixture.Session.CurrentState.WebSocketState);

        if (disposeFails)
        {
            var failure = new IOException("dispose failed");
            connection.DisposeFailure = failure;
            var error = await Assert.ThrowsExactlyAsync<IOException>(() =>
                Task.Run(fixture.Session.Dispose).WaitAsync(Deadline));
            Assert.AreSame(failure, error);
            fixture.Session.Dispose();
        }
        else
        {
            await Task.Run(fixture.Session.Dispose).WaitAsync(Deadline);
        }

        Assert.AreEqual(1, connection.DisposeCount);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => opening.WaitAsync(Deadline));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => first.WaitAsync(Deadline));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => last.WaitAsync(Deadline));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
            fixture.Client.InitWebSocketAsync().WaitAsync(Deadline));
        Assert.AreEqual(before, fixture.Session.CurrentState);
        fixture.AssertSingleShutdown();
    }

    [TestMethod]
    public async Task DisposedWarmupQueueHonorsCancellationBeforeCallbackRuns()
    {
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { OnConnect = _ => resume.Task };
        using var fixture = new WarmupFixture(connection);
        using var caller = new CancellationTokenSource();
        var before = fixture.Session.CurrentState;
        var opening = fixture.Client.InitWebSocketAsync();
        await connection.Connecting.Task.WaitAsync(Deadline);
        var queued = fixture.Client.InitWebSocketAsync(caller.Token);
        var other = fixture.Client.InitWebSocketAsync();
        await Task.Run(fixture.Session.Dispose).WaitAsync(Deadline);

        await PausedCancellation.RunAsync(caller, async () =>
        {
            Assert.IsFalse(queued.IsCompleted);
            Assert.IsFalse(other.IsCompleted);
            resume.SetResult();
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => opening.WaitAsync(Deadline));
            await AssertCancelledAsync(queued, caller.Token);
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => other.WaitAsync(Deadline));
        });

        Assert.AreEqual(before, fixture.Session.CurrentState);
        fixture.AssertSingleShutdown();
    }

    [TestMethod]
    public async Task ConcurrentDisposalsReturnBeforeConnectFailureAndPreserveItsCause()
    {
        using var resume = new ManualResetEventSlim();
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection
        {
            OnConnect = async token =>
            {
                using var registration = token.Register(() =>
                {
                    stopping.SetResult();
                    if (!resume.Wait(Deadline)) throw new TimeoutException();
                });
                await connect.Task;
            }
        };
        using var fixture = new WarmupFixture(connection);
        var before = fixture.Session.CurrentState;
        var opening = fixture.Client.InitWebSocketAsync();
        await connection.Connecting.Task.WaitAsync(Deadline);
        var dispose = Task.Run(fixture.Session.Dispose);
        try
        {
            await stopping.Task.WaitAsync(Deadline);
            await Task.Run(fixture.Session.Dispose).WaitAsync(Deadline);
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
                fixture.Client.InitWebSocketAsync().WaitAsync(Deadline));
        }
        finally
        {
            resume.Set();
        }

        await dispose.WaitAsync(Deadline);
        Assert.IsFalse(opening.IsCompleted);
        var failure = new IOException("connection failed");
        connect.SetException(failure);
        var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() => opening.WaitAsync(Deadline));
        Assert.AreSame(failure, error.InnerException);
        Assert.AreEqual(before, fixture.Session.CurrentState);
        fixture.AssertSingleShutdown();
    }

    [TestMethod]
    public async Task CallerCancellationDuringConnectKeepsItsTokenAcrossDispose()
    {
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection
        {
            OnConnect = async token =>
            {
                await resume.Task;
                token.ThrowIfCancellationRequested();
            }
        };
        using var fixture = new WarmupFixture(connection);
        using var caller = new CancellationTokenSource();
        var before = fixture.Session.CurrentState;
        var opening = fixture.Client.InitWebSocketAsync(caller.Token);
        await connection.Connecting.Task.WaitAsync(Deadline);
        caller.Cancel();
        await Task.Run(fixture.Session.Dispose).WaitAsync(Deadline);
        resume.SetResult();

        await AssertCancelledAsync(opening, caller.Token);
        Assert.AreEqual(before, fixture.Session.CurrentState);
        fixture.AssertSingleShutdown();
    }

    [TestMethod]
    public async Task QueuedWarmupNeverReachesCoreWhenActiveWarmupSucceedsAfterDispose()
    {
        // 让底层在释放后仍可连接，避免引擎自己的关闭检查掩盖会话放行了排队者。
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connects = 0;
        var socket = new SessionStateRecordingWsCore(_ =>
        {
            Interlocked.Increment(ref connects);
            return resume.Task;
        });
        using var session = new TiebaClientSession(new TiebaOptions { Bduss = new string('b', 192) },
            new SessionStateNoOpHttpCore(), socket);
        var client = new ClientModule(new ClientProtocol(new TiebaOperationDispatcher(session)));
        using var caller = new CancellationTokenSource();
        var active = client.InitWebSocketAsync();
        var waiting = client.InitWebSocketAsync();
        var cancelled = client.InitWebSocketAsync(caller.Token);
        Assert.AreEqual(1, connects);
        Assert.IsFalse(waiting.IsCompleted);
        Assert.IsFalse(cancelled.IsCompleted);

        await Task.Run(session.Dispose).WaitAsync(Deadline);
        caller.Cancel();
        await AssertCancelledAsync(cancelled, caller.Token);
        Assert.IsFalse(active.IsCompleted);
        resume.SetResult();

        await active.WaitAsync(Deadline);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => waiting.WaitAsync(Deadline));
        Assert.AreEqual(1, connects);
        Assert.AreEqual(TiebaSessionResourceState.Ready, session.CurrentState.WebSocketState);
    }

    [TestMethod]
    public async Task DisposeAfterHandshakePreservesCompletedWarmupAndRejectsFurtherCalls()
    {
        var connection = new ControlledWebSocketConnection();
        using var fixture = new WarmupFixture(connection);
        var opening = fixture.Client.InitWebSocketAsync();
        await connection.Sent.Task.WaitAsync(Deadline);
        Assert.AreEqual(1001, connection.LastCommand);
        connection.Receive.SetResult(new TiebaWebSocketFrameCodec().Pack([], 1001, connection.LastRequestId, null));
        await opening.WaitAsync(Deadline);

        fixture.Session.Dispose();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
            fixture.Client.InitWebSocketAsync().WaitAsync(Deadline));
        Assert.IsTrue(opening.IsCompletedSuccessfully);
        Assert.AreEqual(TiebaSessionResourceState.Ready, fixture.Session.CurrentState.WebSocketState);
        fixture.AssertSingleShutdown(handshakeCount: 1);
    }

    private static async Task AssertCancelledAsync(Task task, CancellationToken caller)
    {
        var failure = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            task.WaitAsync(Deadline, CancellationToken.None));
        Assert.IsTrue(task.IsCanceled);
        Assert.AreEqual(caller, failure.CancellationToken);
    }

    private sealed class WarmupFixture : IDisposable
    {
        private readonly ControlledHttpHandler _http = new((_, _) => throw new InvalidOperationException());
        private readonly ControlledWebSocketConnection _connection;
        internal TiebaClientSession Session { get; }
        internal ClientModule Client { get; }

        internal WarmupFixture(ControlledWebSocketConnection connection)
        {
            _connection = connection;
            var options = new TiebaOptions { Bduss = new string('b', 192) };
            var socket = new WebsocketCore(null, new(), new(), connection, TiebaWebSocketOptions.Default, connection);
            Session = new TiebaClientSession(options, new HttpCore(options, new HttpClient(_http), ownsHttpClient: true),
                socket);
            Client = new ClientModule(new ClientProtocol(new TiebaOperationDispatcher(Session)));
        }

        internal void AssertSingleShutdown(int handshakeCount = 0)
        {
            Assert.AreEqual(1, _connection.CreateCount);
            Assert.AreEqual(1, _connection.ConnectCount);
            Assert.AreEqual(handshakeCount, _connection.SendCount);
            Assert.AreEqual(0, _connection.CloseCount);
            Assert.AreEqual(1, _connection.DisposeCount);
            Assert.AreEqual(0, _http.SendCount);
        }

        public void Dispose() => Session.Dispose();
    }
}
