#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class WebSocketShutdownTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ObserverYieldsAndDoesNotWaitOnItself()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watchdog = deadline.Token.Register(() => blocked.TrySetCanceled());
        try
        {
            var skipped = TiebaWebSocketEngine.ObserveBackgroundTaskAsync(blocked.Task, default, false);
            Assert.IsTrue(skipped.IsCompletedSuccessfully);
            Assert.IsNull(await skipped);
            var pending = TiebaWebSocketEngine.ObserveBackgroundTaskAsync(blocked.Task, default, true);
            Assert.IsFalse(pending.IsCompleted);
            var failure = new IOException("fixture");
            blocked.SetException(failure);
            Assert.AreSame(failure, await pending.WaitAsync(deadline.Token));
        }
        finally
        {
            blocked.TrySetCanceled();
        }
    }

    [TestMethod]
    public async Task ObserverAcceptsMissingAndCompletedTasks()
    {
        var missing = TiebaWebSocketEngine.ObserveBackgroundTaskAsync(null, default, true);
        Assert.IsTrue(missing.IsCompletedSuccessfully);
        Assert.IsNull(await missing);
        Assert.IsNull(await TiebaWebSocketEngine.ObserveBackgroundTaskAsync(Task.CompletedTask, default, true));
    }

    [TestMethod]
    public async Task ObserverNormalizesCancellationOnlyDuringLifetimeShutdown()
    {
        using var lifetime = new CancellationTokenSource();
        using var unrelated = new CancellationTokenSource();
        unrelated.Cancel();
        var canceled = Task.FromCanceled(unrelated.Token);

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            TiebaWebSocketEngine.ObserveBackgroundTaskAsync(canceled, lifetime.Token, true));
        Assert.AreEqual(unrelated.Token, error.CancellationToken);

        lifetime.Cancel();
        Assert.IsNull(await TiebaWebSocketEngine.ObserveBackgroundTaskAsync(
            Task.FromCanceled(lifetime.Token), lifetime.Token, true));
        // 旧实现按连接生命周期状态判断，两个令牌都取消时也归一化。
        Assert.IsNull(await TiebaWebSocketEngine.ObserveBackgroundTaskAsync(canceled, lifetime.Token, true));
    }

    [TestMethod]
    public async Task ObserverReturnsRecognizedFailuresAndPropagatesUnexpectedOnes()
    {
        Exception[] failures =
        [
            new TiebaWebSocketConnectionLostException("lost"), new WebSocketException(), new HttpRequestException(),
            new IOException(), new ObjectDisposedException("fixture"), new InvalidDataException(),
            new ChannelClosedException(), new InvalidOperationException(), new CryptographicException(),
            new TiebaProtocolException("protocol")
        ];
        foreach (var failure in failures)
            Assert.AreSame(failure, await TiebaWebSocketEngine.ObserveBackgroundTaskAsync(
                Task.FromException(failure), default, true));

        var unexpected = new FormatException();
        Assert.AreSame(unexpected, await Assert.ThrowsExactlyAsync<FormatException>(() =>
            TiebaWebSocketEngine.ObserveBackgroundTaskAsync(Task.FromException(unexpected), default, true)));
    }

    [TestMethod]
    public async Task CloseYieldsToCallerUntilBackgroundTasksExit()
    {
        await using var exchange = new PendingExchange(holdBackgroundTasks: true);
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var secondRequest = exchange.Engine.SendAsync(43, [2], cancellationToken: exchange.Deadline);
        using var independentCaller = new CancellationTokenSource();
        var canceledRequest = exchange.Engine.SendAsync(44, [3], cancellationToken: independentCaller.Token);
        Assert.AreEqual(3, connection.SendCount);
        independentCaller.Cancel();
        var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            canceledRequest.WaitAsync(exchange.Deadline));
        Assert.AreEqual(independentCaller.Token, canceled.CancellationToken);

        connection.Close.SetResult();
        using var watchdog = exchange.Deadline.Register(() =>
        {
            connection.Receive.TrySetCanceled();
            connection.Heartbeat.TrySetCanceled();
        });

        var closing = exchange.Engine.CloseAsync();
        Assert.IsTrue(connection.Closing.Task.IsCompletedSuccessfully);
        Assert.IsFalse(closing.IsCompleted);
        Assert.AreEqual(0, connection.DisposeCount);
        connection.Receive.SetCanceled();
        Assert.IsFalse(closing.IsCompleted);
        Assert.IsFalse(exchange.Request.IsCompleted);
        Assert.IsFalse(secondRequest.IsCompleted);
        Assert.IsFalse(exchange.Push.IsCompleted);
        connection.Heartbeat.SetCanceled();
        await closing.WaitAsync(exchange.Deadline);

        Assert.AreEqual(1, connection.DisposeCount);
        Assert.IsFalse(await exchange.Push.WaitAsync(exchange.Deadline));
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            secondRequest.WaitAsync(exchange.Deadline));
        Assert.IsTrue(canceledRequest.IsCanceled);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(3, connection.SendCount);
    }

    [TestMethod]
    public async Task PendingRequestMapsSingleCloseErrorAfterTransportSelection()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var close = new IOException("close");
        exchange.Connection.Close.SetException(close);
        Assert.AreSame(close, await Assert.ThrowsExactlyAsync<IOException>(() =>
            exchange.Engine.CloseAsync().WaitAsync(exchange.Deadline)));
        Assert.AreSame(close, await Assert.ThrowsExactlyAsync<IOException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        var request = await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
        Assert.AreSame(close, request.InnerException);
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    public async Task SendFailureDoesNotWaitForAnotherOwnerToFinishClosing()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.SendCompletion = send.Task;
        var sending = exchange.Engine.SendAsync(43, [2]);
        await connection.SecondSent.Task.WaitAsync(exchange.Deadline);
        var id = connection.LastRequestId;
        // 关闭会先摘除连接、取消推送。保留旧路由，直接验证它不会再认领迟到响应。
        var field = typeof(TiebaWebSocketEngine).GetField("_currentConnection",
            BindingFlags.NonPublic | BindingFlags.Instance);
        var router = Assert.IsInstanceOfType<TiebaWebSocketConnectionContext>(field?.GetValue(exchange.Engine)).Router;
        var closing = exchange.Engine.CloseAsync();
        await connection.Closing.Task.WaitAsync(exchange.Deadline);

        var failure = new WebSocketException();
        send.SetException(failure);
        var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            sending.WaitAsync(exchange.Deadline));
        Assert.AreSame(failure, error.InnerException);
        Assert.IsFalse(closing.IsCompleted);
        Assert.IsFalse(exchange.Request.IsCompleted);
        Assert.IsFalse(router.TryCompletePending(new WSRes { Cmd = 43, ReqId = id }));
        connection.Close.SetResult();
        await closing.WaitAsync(exchange.Deadline);
        await exchange.AssertDisconnectedAsync();
        exchange.AssertClosedOnce(expectedSends: 2);
    }

    [TestMethod]
    public async Task UnsettledSenderReportsReleaseFailureAfterNotifyingOtherReaders()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var failure = new InvalidOperationException("send");
        var release = new IOException("dispose");
        connection.SendCompletion = Task.FromException(failure);
        connection.DisposeFailure = release;
        connection.Close.SetResult();

        var sender = exchange.Engine.SendAsync(43, [2]);
        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() => sender.WaitAsync(exchange.Deadline));
        var trigger = Assert.IsInstanceOfType<TiebaWebSocketConnectionLostException>(AssertPair(error, release));
        Assert.AreSame(failure, trigger.InnerException);
        Assert.AreSame(trigger, await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline)));
        Assert.AreSame(trigger, await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        exchange.AssertClosedOnce(expectedSends: 2);
    }

    [TestMethod]
    public async Task DisposeFailsPendingRequestAndEndsPushWithoutClosingSocket()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();

        exchange.Engine.Dispose();
        exchange.Engine.Dispose();

        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
        Assert.IsFalse(await exchange.Push.WaitAsync(exchange.Deadline));
        Assert.AreEqual(0, exchange.Connection.CloseCount);
        Assert.AreEqual(1, exchange.Connection.DisposeCount);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
            exchange.Engine.SendAsync(42, [], cancellationToken: exchange.Deadline));
        Assert.AreEqual(1, exchange.Connection.SendCount);
    }

    [TestMethod]
    public async Task DisposeReportsFailureOnceAfterCompletingReaders()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var dispose = new IOException("dispose");
        connection.DisposeFailure = dispose;

        Assert.AreSame(dispose, Assert.ThrowsExactly<IOException>(exchange.Engine.Dispose));
        exchange.Engine.Dispose();

        Assert.IsFalse(await exchange.Push.WaitAsync(exchange.Deadline));
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(1, connection.SendCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DisposeCompletesReadersEvenWhenCancellationCallbackThrows(bool disposeFails)
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var callback = new FormatException("callback");
        var release = new IOException("release");
        if (disposeFails) connection.DisposeFailure = release;
        using var registration = connection.ReceiveToken.Register(() => throw callback);

        var error = Assert.ThrowsExactly<AggregateException>(exchange.Engine.Dispose);
        exchange.Engine.Dispose();
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(1, connection.SendCount);
        await exchange.AssertDisconnectedAsync();
        var cancellation = disposeFails ? Assert.IsInstanceOfType<AggregateException>(AssertPair(error, release)) : error;
        CollectionAssert.AreEqual(new Exception[] { callback }, cancellation.Flatten().InnerExceptions);
    }

    [TestMethod]
    public async Task DisposeCannotTakeOverAnExplicitClose()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var closing = exchange.Engine.CloseAsync();
        await connection.Closing.Task.WaitAsync(exchange.Deadline);
        exchange.Engine.Dispose();
        Assert.AreEqual(0, connection.DisposeCount);
        Assert.IsFalse(exchange.Request.IsCompleted);
        Assert.IsFalse(exchange.Push.IsCompleted);

        connection.Close.SetResult();
        await closing.WaitAsync(exchange.Deadline);
        await exchange.AssertDisconnectedAsync();
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    public async Task CallerCancellationAfterSendLeavesPushOpenUntilClose()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();

        await exchange.CancelRequestAsync();
        Assert.IsFalse(exchange.Push.IsCompleted);
        Assert.AreEqual(0, exchange.Connection.CloseCount);

        exchange.Connection.Close.SetResult();
        await exchange.Engine.CloseAsync().WaitAsync(exchange.Deadline);
        Assert.IsFalse(await exchange.Push.WaitAsync(exchange.Deadline));
        Assert.AreEqual(1, exchange.Connection.DisposeCount);
        Assert.AreEqual(1, exchange.Connection.SendCount);
    }

    [TestMethod]
    public async Task PushReaderCancellationLeavesRequestPendingUntilClose()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();

        await exchange.CancelPushAsync();
        Assert.IsFalse(exchange.Request.IsCompleted);
        Assert.IsFalse(exchange.Connection.ReceiveToken.IsCancellationRequested);
        Assert.AreEqual(0, exchange.Connection.CloseCount);
        Assert.AreEqual(0, exchange.Connection.DisposeCount);

        exchange.Connection.Close.SetResult();
        await exchange.Engine.CloseAsync().WaitAsync(exchange.Deadline);
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    public async Task GracefulCloseEndsPendingRequestsAndDrainsPush()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;

        var closing = exchange.Engine.CloseAsync();
        Assert.AreEqual(WebSocketCloseStatus.NormalClosure, await connection.Closing.Task.WaitAsync(exchange.Deadline));
        await exchange.Engine.CloseAsync().WaitAsync(exchange.Deadline);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            exchange.Engine.SendAsync(42, [], cancellationToken: exchange.Deadline));
        Assert.AreEqual(2, connection.CreateCount);
        Assert.IsFalse(exchange.Request.IsCompleted);
        Assert.IsFalse(exchange.Push.IsCompleted);
        connection.Close.SetResult();
        await closing.WaitAsync(exchange.Deadline);

        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(1, connection.SendCount);
        Assert.IsFalse(await exchange.Push.WaitAsync(exchange.Deadline));
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
    }

    [TestMethod]
    public async Task GracefulClosePreservesBufferedPushesInOrder()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        var codec = new TiebaWebSocketFrameCodec();
        var connection = new ControlledWebSocketConnection(
            codec.Pack([10], 70, 0, null), codec.Pack([20], 71, 0, null), codec.Pack([30], 72, 0, null));
        using var engine = new TiebaWebSocketEngine(() => null, codec, new(), connection,
            TiebaWebSocketOptions.Default, connection);
        await using var reader = engine.ListenAsync(deadline.Token).GetAsyncEnumerator();

        Assert.IsTrue(await reader.MoveNextAsync().AsTask().WaitAsync(deadline.Token));
        Assert.AreEqual(70, reader.Current.Cmd);
        // 再次等待读取底层帧时，后两个推送已进入路由器，应用尚未读取。
        await connection.Receiving.Task.WaitAsync(deadline.Token);
        var request = engine.SendAsync(42, [1], cancellationToken: deadline.Token);
        Assert.AreEqual(1, connection.SendCount);
        Assert.IsFalse(request.IsCompleted);
        connection.Close.SetResult();
        await engine.CloseAsync().WaitAsync(deadline.Token);

        Assert.IsTrue(await reader.MoveNextAsync().AsTask().WaitAsync(deadline.Token));
        Assert.AreEqual(71, reader.Current.Cmd);
        CollectionAssert.AreEqual(new byte[] { 20 }, reader.Current.Payload.Data.ToByteArray());
        Assert.IsTrue(await reader.MoveNextAsync().AsTask().WaitAsync(deadline.Token));
        Assert.AreEqual(72, reader.Current.Cmd);
        CollectionAssert.AreEqual(new byte[] { 30 }, reader.Current.Payload.Data.ToByteArray());
        Assert.IsFalse(await reader.MoveNextAsync().AsTask().WaitAsync(deadline.Token));
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => request.WaitAsync(deadline.Token));
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CanceledCloseCleansUpBeforeReturning(bool preCanceled)
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        using var caller = new CancellationTokenSource();
        if (preCanceled) caller.Cancel();

        var closing = exchange.Engine.CloseAsync(caller.Token);
        Assert.AreEqual(WebSocketCloseStatus.NormalClosure, await connection.Closing.Task.WaitAsync(exchange.Deadline));
        if (!preCanceled) caller.Cancel();

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => closing.WaitAsync(exchange.Deadline));
        Assert.AreEqual(caller.Token, error.CancellationToken);
        Assert.IsTrue(closing.IsCanceled);
        Assert.AreEqual(1, connection.DisposeCount);
        await exchange.AssertDisconnectedAsync();

        await exchange.Engine.CloseAsync(caller.Token).WaitAsync(exchange.Deadline);
        exchange.Engine.Dispose();
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CanceledCloseReportsCallerTokenWhenSocketUsesAnotherToken(bool useLinkedToken)
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        using var caller = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller.Token);
        caller.Cancel();
        var original = new OperationCanceledException(useLinkedToken ? linked.Token : default);
        connection.Close.SetException(original);

        var closing = exchange.Engine.CloseAsync(caller.Token);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => closing.WaitAsync(exchange.Deadline));
        Assert.IsTrue(closing.IsCanceled);
        Assert.AreEqual(caller.Token, error.CancellationToken);
        Assert.AreSame(original, error.InnerException);
        await exchange.AssertDisconnectedAsync();
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    public async Task SocketCancellationWithoutCallerCancellationReachesReadersAsIndependentFailure()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        using var caller = new CancellationTokenSource();
        var original = new OperationCanceledException(new CancellationToken(true));
        connection.Close.SetException(original);

        var closing = exchange.Engine.CloseAsync(caller.Token);
        Assert.AreSame(original, await Assert.ThrowsAsync<OperationCanceledException>(() =>
            closing.WaitAsync(exchange.Deadline)));
        Assert.AreSame(original, await Assert.ThrowsAsync<OperationCanceledException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline)));
        Assert.AreSame(original, await Assert.ThrowsAsync<OperationCanceledException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    public async Task CancellationAfterSocketCloseSucceedsDoesNotChangeOutcome()
    {
        await using var exchange = new PendingExchange(holdBackgroundTasks: true);
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        using var caller = new CancellationTokenSource();

        var closing = exchange.Engine.CloseAsync(caller.Token);
        await connection.Closing.Task.WaitAsync(exchange.Deadline);
        connection.Close.SetResult();
        Assert.IsNull(await connection.CloseCompleted.Task.WaitAsync(exchange.Deadline));
        caller.Cancel();
        Assert.IsFalse(closing.IsCompleted);
        connection.Receive.SetCanceled();
        connection.Heartbeat.SetCanceled();
        await closing.WaitAsync(exchange.Deadline);

        exchange.AssertClosedOnce();
        await exchange.AssertDisconnectedAsync();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CanceledClosePreservesIndependentCancellationAndBackgroundFailures(bool disposeFails)
    {
        await using var exchange = new PendingExchange(holdBackgroundTasks: true);
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        using var caller = new CancellationTokenSource();
        var request = exchange.Engine.SendAsync(43, [2], cancellationToken: exchange.Deadline);
        var listener = new FormatException("listener");
        var heartbeat = new TiebaProtocolException("heartbeat");
        var dispose = new IOException("dispose");
        if (disposeFails) connection.DisposeFailure = dispose;

        var closing = exchange.Engine.CloseAsync(caller.Token);
        await connection.Closing.Task.WaitAsync(exchange.Deadline);
        await exchange.CancelRequestAsync();
        caller.Cancel();
        var original = await connection.CloseCompleted.Task.WaitAsync(exchange.Deadline);
        connection.Heartbeat.SetException(heartbeat);
        Assert.IsFalse(closing.IsCompleted);
        Assert.IsFalse(request.IsCompleted);
        Assert.IsFalse(exchange.Push.IsCompleted);
        Assert.AreEqual(0, connection.DisposeCount);
        connection.Receive.SetException(listener);

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => closing.WaitAsync(exchange.Deadline));
        Assert.IsTrue(closing.IsCanceled);
        Assert.AreEqual(caller.Token, error.CancellationToken);
        if (disposeFails)
        {
            var beforeDispose = AssertPair(error.InnerException, dispose);
            var beforeHeartbeat = AssertPair(beforeDispose, heartbeat);
            Assert.AreSame(original, AssertPair(beforeHeartbeat, listener));
        }
        else
        {
            Assert.AreSame(original, error);
        }

        Assert.IsTrue(exchange.Request.IsCanceled);
        var failures = await Assert.ThrowsExactlyAsync<AggregateException>(() => request.WaitAsync(exchange.Deadline));
        Assert.AreSame(listener, AssertPair(failures, heartbeat));
        Assert.AreSame(failures, await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        exchange.AssertClosedOnce(expectedSends: 2);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DisposeFailureDoesNotChangeCompletedReaders(bool cancelClose)
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        using var caller = new CancellationTokenSource();
        var dispose = new IOException("dispose");
        connection.DisposeFailure = dispose;

        var closing = exchange.Engine.CloseAsync(caller.Token);
        await connection.Closing.Task.WaitAsync(exchange.Deadline);
        if (cancelClose)
        {
            caller.Cancel();
            var original = await connection.CloseCompleted.Task.WaitAsync(exchange.Deadline);
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => closing.WaitAsync(exchange.Deadline));
            Assert.IsTrue(closing.IsCanceled);
            Assert.AreEqual(caller.Token, error.CancellationToken);
            Assert.AreSame(original, AssertPair(error.InnerException, dispose));
        }
        else
        {
            connection.Close.SetResult();
            Assert.AreSame(dispose, await Assert.ThrowsExactlyAsync<IOException>(() =>
                closing.WaitAsync(exchange.Deadline)));
        }

        await exchange.AssertDisconnectedAsync();
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    public async Task UnexpectedCloseFailurePrecedesDisposeFailureAndReachesReaders()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var close = new FormatException("close");
        var dispose = new IOException("dispose");
        connection.DisposeFailure = dispose;
        connection.Close.SetException(close);

        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Engine.CloseAsync().WaitAsync(exchange.Deadline));
        Assert.AreSame(close, AssertPair(error, dispose));
        Assert.AreSame(close, await Assert.ThrowsExactlyAsync<FormatException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline)));
        Assert.AreSame(close, await Assert.ThrowsExactlyAsync<FormatException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        exchange.AssertClosedOnce();
    }

    [TestMethod]
    public async Task ThrowingLifetimeCallbackDoesNotSkipCloseOrBackgroundObservation()
    {
        await using var exchange = new PendingExchange(holdBackgroundTasks: true);
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var callback = new FormatException("callback");
        using var registration = connection.ReceiveToken.Register(() => throw callback);
        var close = new IOException("close");
        var heartbeat = new FormatException("heartbeat");
        connection.Close.SetException(close);

        var closing = exchange.Engine.CloseAsync();
        connection.Receive.SetCanceled();
        connection.Heartbeat.SetException(heartbeat);

        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() => closing.WaitAsync(exchange.Deadline));
        var beforeHeartbeat = AssertPair(error, heartbeat);
        var canceled = Assert.IsInstanceOfType<AggregateException>(AssertPair(beforeHeartbeat, close));
        CollectionAssert.AreEqual(new Exception[] { callback }, canceled.InnerExceptions);
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline)));
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        exchange.AssertClosedOnce();
    }

    private static Exception AssertPair(Exception? error, Exception last)
    {
        var pair = Assert.IsInstanceOfType<AggregateException>(error);
        Assert.HasCount(2, pair.InnerExceptions);
        Assert.AreSame(last, pair.InnerExceptions[1]);
        return pair.InnerExceptions[0];
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public async Task ExactlyOneOwnerClosesConnection(bool listenerFirst, bool otherLoopFails)
    {
        await using var exchange = new PendingExchange(holdBackgroundTasks: otherLoopFails);
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var failure = new IOException("fixture");

        if (listenerFirst) connection.Receive.SetException(failure);
        else connection.Heartbeat.SetException(failure);

        Assert.AreEqual(WebSocketCloseStatus.InternalServerError,
            await connection.Closing.Task.WaitAsync(exchange.Deadline));
        if (otherLoopFails)
        {
            var competing = new IOException("second failure");
            if (listenerFirst) connection.Heartbeat.SetException(competing);
            else connection.Receive.SetException(competing);
        }

        await exchange.Engine.CloseAsync().WaitAsync(exchange.Deadline);
        exchange.Engine.Dispose();
        Assert.AreEqual(0, connection.DisposeCount);
        connection.Close.SetResult();
        await connection.Disposed.Task.WaitAsync(exchange.Deadline);

        var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
        Assert.AreSame(failure, error.InnerException);
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(1, connection.SendCount);
    }

    [TestMethod]
    public async Task ListenerFailurePrecedesCloseAndUnhandledHeartbeatFailures()
    {
        await using var exchange = new PendingExchange(holdBackgroundTasks: true);
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var listener = new IOException("listener");
        var close = new WebSocketException();
        var heartbeat = new TiebaProtocolException("heartbeat");

        connection.Receive.SetException(listener);
        Assert.AreEqual(WebSocketCloseStatus.InternalServerError,
            await connection.Closing.Task.WaitAsync(exchange.Deadline));
        connection.Heartbeat.SetException(heartbeat);
        connection.Close.SetException(close);
        await connection.Disposed.Task.WaitAsync(exchange.Deadline);

        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline));
        var trigger = AssertPair(AssertPair(error, heartbeat), close);
        Assert.AreSame(listener, Assert.IsInstanceOfType<TiebaWebSocketConnectionLostException>(trigger).InnerException);
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
        Assert.AreEqual(1, connection.SendCount);
    }

    [TestMethod]
    public async Task CloseReportsNestedErrorsInCloseListenerHeartbeatOrder()
    {
        Exception[] failures =
        [
            new WebSocketException(), new IOException("close"), new ObjectDisposedException("fixture"),
            new InvalidOperationException("close")
        ];
        foreach (var failure in failures) await AssertNestedErrorsAsync(failure);
    }

    private static async Task AssertNestedErrorsAsync(Exception close)
    {
        await using var exchange = new PendingExchange(holdBackgroundTasks: true);
        await exchange.WaitUntilReadyAsync();
        var connection = exchange.Connection;
        var listener = new HttpRequestException("listener");
        var heartbeat = new TiebaProtocolException("heartbeat");

        var closing = exchange.Engine.CloseAsync();
        await connection.Closing.Task.WaitAsync(exchange.Deadline);
        connection.Heartbeat.SetException(heartbeat);
        connection.Receive.SetException(listener);
        connection.Close.SetException(close);

        var error = await Assert.ThrowsExactlyAsync<AggregateException>(() => closing.WaitAsync(exchange.Deadline));
        Assert.HasCount(2, error.InnerExceptions);
        var first = Assert.IsInstanceOfType<AggregateException>(error.InnerExceptions[0]);
        CollectionAssert.AreEqual(new Exception[] { close, listener }, first.InnerExceptions);
        Assert.AreSame(heartbeat, error.InnerExceptions[1]);
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Request.WaitAsync(exchange.Deadline)));
        Assert.AreSame(error, await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline)));
        Assert.AreEqual(1, connection.DisposeCount);
    }

    private sealed class PendingExchange : IAsyncDisposable
    {
        private readonly CancellationTokenSource _deadline = new(Timeout);
        private readonly CancellationTokenSource _caller = new();
        private readonly IAsyncEnumerator<WSRes> _reader;
        private readonly CancellationTokenSource _pushCaller = new();
        internal ControlledWebSocketConnection Connection { get; }
        internal TiebaWebSocketEngine Engine { get; }
        internal Task<WSRes> Request { get; }
        internal Task<bool> Push { get; }
        internal CancellationToken Deadline => _deadline.Token;

        internal PendingExchange(bool holdBackgroundTasks = false)
        {
            Connection = new ControlledWebSocketConnection { HoldBackgroundTasks = holdBackgroundTasks };
            Engine = new TiebaWebSocketEngine(() => null, new(), new(), Connection, TiebaWebSocketOptions.Default,
                Connection);
            Request = Engine.SendAsync(42, [1], cancellationToken: _caller.Token);
            _reader = Engine.ListenAsync(_pushCaller.Token).GetAsyncEnumerator(CancellationToken.None);
            Push = _reader.MoveNextAsync().AsTask();
        }

        internal async Task WaitUntilReadyAsync()
        {
            await Task.WhenAll(Connection.Sent.Task, Connection.Receiving.Task, Connection.Delaying.Task)
                .WaitAsync(Deadline);
            Assert.IsFalse(Request.IsCompleted);
            Assert.IsFalse(Push.IsCompleted);
        }

        internal void AssertClosedOnce(int expectedSends = 1)
        {
            Assert.AreEqual(1, Connection.CloseCount);
            Assert.AreEqual(1, Connection.DisposeCount);
            Assert.AreEqual(expectedSends, Connection.SendCount);
        }

        internal async Task AssertDisconnectedAsync()
        {
            Assert.IsFalse(await Push.WaitAsync(Deadline));
            await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => Request.WaitAsync(Deadline));
        }

        internal async Task CancelRequestAsync()
        {
            _caller.Cancel();
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => Request.WaitAsync(Deadline));
            Assert.AreEqual(_caller.Token, canceled.CancellationToken);
        }

        internal async Task CancelPushAsync()
        {
            _pushCaller.Cancel();
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() =>
                Push.WaitAsync(Timeout, CancellationToken.None));
            Assert.AreEqual(_pushCaller.Token, canceled.CancellationToken);
            Assert.IsTrue(Push.IsCanceled);
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                _caller.Cancel();
                _pushCaller.Cancel();
                Connection.Close.TrySetResult();
                Connection.Receive.TrySetCanceled(CancellationToken.None);
                Connection.Heartbeat.TrySetCanceled(CancellationToken.None);
                Engine.Dispose();

                // 正文已逐个断言终态。清理只等待两个读取者退出，不能重复抛出预期故障或取消。
                var readers = Task.WhenAll(Request, Push);
                await readers.WaitAsync(Timeout, CancellationToken.None)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                Assert.IsTrue(readers.IsCompleted);
                await _reader.DisposeAsync();
            }
            finally
            {
                _pushCaller.Dispose();
                _caller.Dispose();
                _deadline.Dispose();
            }
        }
    }
}
