#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class WebSocketShutdownRaceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task LateRegistrationCannotOutliveShutdown()
    {
        using var context = new TiebaWebSocketConnectionContext(new ControlledWebSocketConnection(), new());
        var oldRouter = context.Router;
        var pending = oldRouter.RegisterPending(91);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = RegisterAfterStopAsync();

        Assert.IsTrue(context.TryBeginShutdown());
        Assert.IsFalse(context.TryBeginShutdown());
        resume.SetResult();
        await late.WaitAsync(Timeout);
        Assert.IsFalse(pending.Task.IsCompleted);

        var failure = new TiebaWebSocketConnectionLostException("old connection");
        oldRouter.FailPending(failure);
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(
            () => pending.Task.WaitAsync(Timeout)));
        Assert.IsFalse(oldRouter.TryCompletePending(new WSRes { ReqId = 91 }));

        async Task RegisterAfterStopAsync()
        {
            await resume.Task;
            Assert.ThrowsExactly<TiebaWebSocketConnectionLostException>(() => oldRouter.RegisterPending(92));
        }
    }

    [TestMethod]
    public async Task OldCloseCannotDetachReplacement()
    {
        var oldConnection = new ControlledWebSocketConnection { HoldBackgroundTasks = true };
        var replacement = new ControlledWebSocketConnection();
        using var engine = CreateEngine(oldConnection, replacement);
        var old = engine.SendAsync(41, [1]);
        await oldConnection.Receiving.Task.WaitAsync(Timeout);
        var closing = engine.CloseAsync();
        await oldConnection.Closing.Task.WaitAsync(Timeout);

        var current = engine.SendAsync(42, [2]);
        await replacement.Sent.Task.WaitAsync(Timeout);
        oldConnection.Receive.SetException(new IOException("late old listener"));
        oldConnection.Close.SetResult();
        await closing.WaitAsync(Timeout);
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => old.WaitAsync(Timeout));

        Assert.AreEqual(1, oldConnection.DisposeCount);
        Assert.AreEqual(0, replacement.DisposeCount);
        Assert.IsFalse(current.IsCompleted);
        var second = engine.SendAsync(43, [3]);
        Assert.AreEqual(2, replacement.SendCount);
        Assert.AreEqual(1, oldConnection.SendCount);
        Assert.AreEqual(1, oldConnection.CloseCount);

        replacement.Close.SetResult();
        await engine.CloseAsync().WaitAsync(Timeout);
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => current.WaitAsync(Timeout));
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => second.WaitAsync(Timeout));
        Assert.AreEqual(1, replacement.DisposeCount);
        Assert.AreEqual(1, replacement.CloseCount);
    }

    [TestMethod]
    public async Task DelayedOpenCannotRepublishClosedConnection()
    {
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // 模拟底层已经完成连接，在关闭后才把成功结果交还给引擎。
        var old = new ControlledWebSocketConnection
        {
            OnConnect = _ => resume.Task.WaitAsync(Timeout, CancellationToken.None)
        };
        var replacement = new ControlledWebSocketConnection();
        using var engine = CreateEngine(old, replacement);
        var opening = engine.ConnectAsync();
        await old.Connecting.Task.WaitAsync(Timeout);
        var closing = engine.CloseAsync();
        await old.Closing.Task.WaitAsync(Timeout);
        var next = engine.ConnectAsync();
        Assert.IsFalse(next.IsCompleted);
        resume.SetResult();

        await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() => opening.WaitAsync(Timeout));
        await next.WaitAsync(Timeout);
        old.Close.SetResult();
        await closing.WaitAsync(Timeout);
        await engine.SendAsync(new WSReq { Cmd = 44 }).WaitAsync(Timeout);
        Assert.AreEqual(1, replacement.SendCount);
        Assert.AreEqual(0, old.SendCount);
        Assert.AreEqual(1, old.DisposeCount);
        Assert.AreEqual(1, old.CloseCount);
        Assert.AreEqual(0, replacement.DisposeCount);
    }

    [TestMethod]
    public async Task ReplyAndIndependentCancellationDuringCloseKeepTheirOwnResults()
    {
        var connection = new ControlledWebSocketConnection { HoldBackgroundTasks = true };
        using var engine = CreateEngine(connection);
        using var caller = new CancellationTokenSource();
        var pending = engine.SendAsync(31, [1]);
        var canceled = engine.SendAsync(32, [2], cancellationToken: caller.Token);
        var success = engine.SendAsync(33, [3]);
        await Task.WhenAll(connection.Receiving.Task, connection.Delaying.Task).WaitAsync(Timeout);
        Assert.AreEqual(3, connection.SendCount);
        Assert.AreEqual(33, connection.LastCommand);
        var id = connection.LastRequestId;
        var closing = engine.CloseAsync();
        await connection.Closing.Task.WaitAsync(Timeout);
        connection.Receive.SetResult(new TiebaWebSocketFrameCodec().Pack([7, 8], 33, id, null));
        caller.Cancel();
        var response = await success.WaitAsync(Timeout);
        Assert.AreEqual(id, response.ReqId);
        CollectionAssert.AreEqual(new byte[] { 7, 8 }, response.Payload.Data.ToByteArray());
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => canceled.WaitAsync(Timeout));
        Assert.AreEqual(caller.Token, error.CancellationToken);
        Assert.IsFalse(pending.IsCompleted);

        connection.Close.SetResult();
        connection.Heartbeat.SetCanceled();
        await closing.WaitAsync(Timeout);
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => pending.WaitAsync(Timeout));
        Assert.IsTrue(canceled.IsCanceled);
        Assert.AreSame(response, await success);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(3, connection.SendCount);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public async Task SettledRequestSurvivesLateSendFailure(bool replyWins, bool disposeFirst)
    {
        using var caller = new CancellationTokenSource();
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(51, [1], cancellationToken: caller.Token);
        var id = await SettleBeforeSendReturnsAsync(connection, caller, replyWins);
        if (disposeFirst) engine.Dispose();
        else connection.Close.SetResult();
        send.SetException(disposeFirst ? new ObjectDisposedException("socket") : new IOException("send"));

        await AssertSettledAsync(request, replyWins, id, caller.Token);
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(disposeFirst ? 0 : 1, connection.CloseCount);
        if (!disposeFirst)
            Assert.AreEqual(WebSocketCloseStatus.InternalServerError, await connection.Closing.Task.WaitAsync(Timeout));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task LateTransportCancellationCannotReplaceSettledRequest(bool replyWins)
    {
        using var caller = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(51, [1], cancellationToken: caller.Token);
        var id = await SettleBeforeSendReturnsAsync(connection, caller, replyWins);
        caller.Cancel();
        send.SetCanceled(linked.Token);
        await AssertSettledAsync(request, replyWins, id, caller.Token);
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(0, connection.DisposeCount);
        connection.Close.SetResult();
        await engine.CloseAsync().WaitAsync(Timeout);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, false)]
    public async Task IndependentSendFailureAfterDisposeKeepsSettledRequest(bool replyWins, bool cancelSend)
    {
        using var caller = new CancellationTokenSource();
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(51, [1], cancellationToken: caller.Token);
        var id = await SettleBeforeSendReturnsAsync(connection, caller, replyWins);
        engine.Dispose();
        if (cancelSend) send.SetCanceled();
        else send.SetException(new FormatException("late failure"));

        Assert.AreEqual(!replyWins, caller.IsCancellationRequested);
        await AssertSettledAsync(request, replyWins, id, caller.Token);
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task IndependentSendFailureBeforeSettlementPropagatesOriginalError(bool cancelSend)
    {
        using var caller = new CancellationTokenSource();
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(51, [1], cancellationToken: caller.Token);
        await connection.Sent.Task.WaitAsync(Timeout);
        if (cancelSend)
        {
            var token = new CancellationToken(true);
            send.SetCanceled(token);
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => request.WaitAsync(Timeout));
            Assert.AreEqual(token, canceled.CancellationToken);
            Assert.IsTrue(request.IsCanceled);
        }
        else
        {
            var failure = new FormatException("early failure");
            send.SetException(failure);
            Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<FormatException>(() => request.WaitAsync(Timeout)));
        }

        Assert.IsFalse(caller.IsCancellationRequested);
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(0, connection.DisposeCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SendOwnerKeepsSettledResultWhenCleanupFails(bool replyWins)
    {
        using var caller = new CancellationTokenSource();
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(51, [1], cancellationToken: caller.Token);
        var id = await SettleBeforeSendReturnsAsync(connection, caller, replyWins);
        connection.SendCompletion = Task.CompletedTask;
        var waiting = engine.SendAsync(54, [2]);
        var failure = new IOException("send");
        var close = new IOException("close");
        connection.DisposeFailure = new IOException("dispose");
        connection.Close.SetException(close);
        send.SetException(failure);

        var other = await Assert.ThrowsExactlyAsync<AggregateException>(() => waiting.WaitAsync(Timeout));
        Assert.HasCount(2, other.InnerExceptions);
        var trigger = Assert.IsInstanceOfType<TiebaWebSocketConnectionLostException>(other.InnerExceptions[0]);
        Assert.AreSame(failure, trigger.InnerException);
        Assert.AreSame(close, other.InnerExceptions[1]);
        await AssertSettledAsync(request, replyWins, id, caller.Token);
        Assert.AreEqual(2, connection.SendCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    private static async Task<int> SettleBeforeSendReturnsAsync(ControlledWebSocketConnection connection,
        CancellationTokenSource caller, bool replyWins)
    {
        await Task.WhenAll(connection.Sent.Task, connection.Receiving.Task)
            .WaitAsync(Timeout, CancellationToken.None);
        var id = connection.LastRequestId;
        if (replyWins)
        {
            connection.Receive.SetResult(new TiebaWebSocketFrameCodec().Pack([7], 51, id, null));
            await connection.ReadingNextFrame.Task.WaitAsync(Timeout, CancellationToken.None);
        }
        else
        {
            caller.Cancel();
        }

        return id;
    }

    private static async Task AssertSettledAsync(Task<WSRes> request, bool replyWins, int id, CancellationToken caller)
    {
        if (replyWins)
        {
            var response = await request.WaitAsync(Timeout, CancellationToken.None);
            Assert.AreEqual(51, response.Cmd);
            Assert.AreEqual(id, response.ReqId);
            CollectionAssert.AreEqual(new byte[] { 7 }, response.Payload.Data.ToByteArray());
        }
        else
        {
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() =>
                request.WaitAsync(Timeout, CancellationToken.None));
            Assert.AreEqual(caller, canceled.CancellationToken);
            Assert.IsTrue(request.IsCanceled);
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task LateSendFailureKeepsAggregateAlreadyDeliveredToReaders(bool cancelSend, bool cancelCaller)
    {
        using var caller = new CancellationTokenSource();
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task, HoldBackgroundTasks = true };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(55, [1], cancellationToken: caller.Token);
        await Task.WhenAll(connection.Sent.Task, connection.Receiving.Task, connection.Delaying.Task).WaitAsync(Timeout);
        var closing = engine.CloseAsync();
        await connection.Closing.Task.WaitAsync(Timeout);
        var close = new IOException("close");
        var background = new FormatException("receive");
        connection.Close.SetException(close);
        connection.Receive.SetException(background);
        connection.Heartbeat.SetCanceled();
        var aggregate = await Assert.ThrowsExactlyAsync<AggregateException>(() => closing.WaitAsync(Timeout));
        CollectionAssert.AreEqual(new Exception[] { close, background }, aggregate.InnerExceptions);

        if (cancelCaller) caller.Cancel();
        if (cancelSend) send.SetCanceled();
        else send.SetException(new ObjectDisposedException("socket"));
        Assert.AreSame(aggregate, await Assert.ThrowsExactlyAsync<AggregateException>(() => request.WaitAsync(Timeout)));
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    public async Task FastConnectRevalidatesIdentityAfterReadingSocketState()
    {
        using var resumeState = new ManualResetEventSlim();
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var old = new ControlledWebSocketConnection
        {
            OnConnect = _ => connected.Task.WaitAsync(Timeout, CancellationToken.None)
        };
        var replacement = new ControlledWebSocketConnection();
        using var engine = CreateEngine(old, replacement);
        var opening = engine.ConnectAsync();
        await old.Connecting.Task.WaitAsync(Timeout);
        old.OnReadState = () =>
        {
            reading.TrySetResult();
            if (!resumeState.Wait(Timeout)) throw new TimeoutException();
        };

        var fast = Task.Run(() => engine.ConnectAsync());
        try
        {
            await reading.Task.WaitAsync(Timeout);
            var closing = engine.CloseAsync();
            await old.Closing.Task.WaitAsync(Timeout);
            connected.SetResult();
            await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() => opening.WaitAsync(Timeout));
            resumeState.Set();
            await fast.WaitAsync(Timeout);
            Assert.AreEqual(1, replacement.CreateCount);
            old.Close.SetResult();
            await closing.WaitAsync(Timeout);
            Assert.AreEqual(1, old.DisposeCount);
            Assert.AreEqual(0, replacement.DisposeCount);
        }
        finally
        {
            resumeState.Set();
            connected.TrySetResult();
            old.Close.TrySetResult();
        }
    }

    [TestMethod]
    public async Task DisposeDuringFactoryCreationReleasesUnpublishedSocket()
    {
        var connection = new ControlledWebSocketConnection();
        using var engine = CreateEngine(connection);
        connection.OnCreate = engine.Dispose;

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => engine.ConnectAsync().WaitAsync(Timeout));
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.IsFalse(connection.Connecting.Task.IsCompleted);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SocketOpeningDistinguishesCallerCancellationFromClose(bool cancelCaller)
    {
        using var caller = new CancellationTokenSource();
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { OnConnect = token => blocked.Task.WaitAsync(Timeout, token) };
        using var engine = CreateEngine(connection);
        var opening = engine.ConnectAsync(caller.Token);
        await connection.Connecting.Task.WaitAsync(Timeout);
        connection.Close.SetResult();

        if (cancelCaller)
        {
            caller.Cancel();
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => opening.WaitAsync(Timeout));
            Assert.AreEqual(caller.Token, canceled.CancellationToken);
            Assert.IsTrue(opening.IsCanceled);
            Assert.AreEqual(WebSocketCloseStatus.InternalServerError, await connection.Closing.Task.WaitAsync(Timeout));
        }
        else
        {
            await engine.CloseAsync().WaitAsync(Timeout);
            var unavailable = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
                () => opening.WaitAsync(Timeout));
            Assert.IsInstanceOfType<TiebaWebSocketConnectionLostException>(unavailable.InnerException);
            Assert.AreEqual(WebSocketCloseStatus.NormalClosure, await connection.Closing.Task.WaitAsync(Timeout));
        }

        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(0, connection.SendCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task InterruptedHandshakeDoesNotPreventFreshHandshake(bool cancelHandshake)
    {
        using var caller = new CancellationTokenSource();
        var old = new ControlledWebSocketConnection();
        var replacement = new ControlledWebSocketConnection();
        var account = new Account();
        using var engine = new TiebaWebSocketEngine(() => account, new(), new(), new ConnectionSequence([old, replacement]),
            TiebaWebSocketOptions.Default, replacement);
        var opening = engine.ConnectAsync(caller.Token);
        await old.Sent.Task.WaitAsync(Timeout);
        Assert.AreEqual(1001, old.LastCommand);

        if (cancelHandshake)
        {
            old.Close.SetResult();
            caller.Cancel();
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => opening.WaitAsync(Timeout));
            Assert.AreEqual(caller.Token, canceled.CancellationToken);
            Assert.IsTrue(opening.IsCanceled);
        }
        else
        {
            using var closer = new CancellationTokenSource();
            var closing = engine.CloseAsync(closer.Token);
            await old.Closing.Task.WaitAsync(Timeout);
            closer.Cancel();
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => closing.WaitAsync(Timeout));
            Assert.AreEqual(closer.Token, canceled.CancellationToken);
            var unavailable = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
                () => opening.WaitAsync(Timeout));
            Assert.IsInstanceOfType<TiebaWebSocketConnectionLostException>(unavailable.InnerException);
        }

        Assert.AreEqual(1, old.SendCount);
        Assert.AreEqual(1, old.CloseCount);
        Assert.AreEqual(1, old.DisposeCount);
        Assert.AreEqual(0, replacement.CreateCount);

        var next = engine.ConnectAsync();
        await replacement.Sent.Task.WaitAsync(Timeout);
        Assert.AreEqual(1001, replacement.LastCommand);
        replacement.Receive.SetResult(new TiebaWebSocketFrameCodec().Pack([1], 1001, replacement.LastRequestId, null));
        await next.WaitAsync(Timeout);
        await engine.ConnectAsync().WaitAsync(Timeout);
        await engine.SendAsync(new WSReq { Cmd = 45 }).WaitAsync(Timeout);
        Assert.AreEqual(45, replacement.LastCommand);
        Assert.AreEqual(2, replacement.SendCount);
        Assert.AreEqual(0, replacement.DisposeCount);
        engine.Dispose();
        Assert.AreEqual(1, replacement.DisposeCount);
        Assert.AreEqual(0, replacement.CloseCount);
    }

    [TestMethod]
    public async Task DisposedConnectQueueHonorsCancellationBeforeCallbackRuns()
    {
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { OnConnect = _ => resume.Task };
        using var engine = CreateEngine(connection);
        using var caller = new CancellationTokenSource();
        var opening = engine.ConnectAsync();
        await connection.Connecting.Task.WaitAsync(Timeout);
        var queued = engine.ConnectAsync(caller.Token);
        var other = engine.ConnectAsync();
        await Task.Run(engine.Dispose).WaitAsync(Timeout);

        await PausedCancellation.RunAsync(caller, async () =>
        {
            Assert.IsFalse(queued.IsCompleted);
            Assert.IsFalse(other.IsCompleted);
            resume.SetResult();
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => opening.WaitAsync(Timeout));
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => queued.WaitAsync(Timeout));
            Assert.AreEqual(caller.Token, error.CancellationToken);
            Assert.IsTrue(queued.IsCanceled);
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => other.WaitAsync(Timeout));
        });

        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(1, connection.ConnectCount);
        Assert.AreEqual(0, connection.SendCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    public async Task DisposeStopsConnectingAndReleasesQueuedCaller()
    {
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { OnConnect = token => blocked.Task.WaitAsync(Timeout, token) };
        using var engine = CreateEngine(connection);
        var opening = engine.ConnectAsync();
        await connection.Connecting.Task.WaitAsync(Timeout);
        var queued = engine.ConnectAsync();
        Assert.IsFalse(queued.IsCompleted);

        engine.Dispose();
        engine.Dispose();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => opening.WaitAsync(Timeout));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => queued.WaitAsync(Timeout));
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(0, connection.SendCount);
    }

    private static TiebaWebSocketEngine CreateEngine(params ControlledWebSocketConnection[] connections)
        => new(() => null, new(), new(), new ConnectionSequence(connections), TiebaWebSocketOptions.Default,
            connections[^1]);

    private sealed class ConnectionSequence(ControlledWebSocketConnection[] connections) : ITiebaWebSocketConnectionFactory
    {
        private readonly Queue<ControlledWebSocketConnection> _connections = new(connections);

        public ITiebaWebSocketConnection CreateConnection() => _connections.Dequeue().CreateConnection();
    }
}
