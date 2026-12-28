#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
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
    public async Task CanceledCloseCurrentlyLeavesConnectionUndisposedAndBothReadersPending()
    {
        await using var exchange = new PendingExchange();
        await exchange.WaitUntilReadyAsync();
        using var caller = new CancellationTokenSource();

        var closing = exchange.Engine.CloseAsync(caller.Token);
        await exchange.Connection.Closing.Task.WaitAsync(exchange.Deadline);
        caller.Cancel();
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => closing.WaitAsync(exchange.Deadline));
        Assert.AreEqual(caller.Token, error.CancellationToken);

        await exchange.Engine.CloseAsync().WaitAsync(exchange.Deadline);
        exchange.Engine.Dispose();
        Assert.AreEqual(1, exchange.Connection.CloseCount);
        Assert.AreEqual(0, exchange.Connection.DisposeCount);
        Assert.IsFalse(exchange.Request.IsCompleted);
        Assert.IsFalse(exchange.Push.IsCompleted);
        await exchange.CancelRequestAsync();
        exchange.PushCaller.Cancel();
        var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            exchange.Push.WaitAsync(exchange.Deadline));
        Assert.AreEqual(exchange.PushCaller.Token, canceled.CancellationToken);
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
        internal CancellationTokenSource PushCaller { get; } = new();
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
            _reader = Engine.ListenAsync(PushCaller.Token).GetAsyncEnumerator();
            Push = _reader.MoveNextAsync().AsTask();
        }

        internal async Task WaitUntilReadyAsync()
        {
            await Task.WhenAll(Connection.Sent.Task, Connection.Receiving.Task, Connection.Delaying.Task)
                .WaitAsync(Deadline);
            Assert.IsFalse(Request.IsCompleted);
            Assert.IsFalse(Push.IsCompleted);
        }

        internal async Task CancelRequestAsync()
        {
            _caller.Cancel();
            var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => Request.WaitAsync(Deadline));
            Assert.AreEqual(_caller.Token, canceled.CancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                _caller.Cancel();
                PushCaller.Cancel();
                Connection.Close.TrySetResult();
                Connection.Receive.TrySetCanceled();
                Connection.Heartbeat.TrySetCanceled();
                Engine.Dispose();
                if (Connection.DisposeCount == 0) Connection.Dispose();

                // 正文已逐个断言终态。清理只等待两个读取者退出，不能重复抛出预期故障或取消。
                var readers = Task.WhenAll(Request, Push);
                await readers.WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                Assert.IsTrue(readers.IsCompleted);
                await _reader.DisposeAsync();
            }
            finally
            {
                PushCaller.Dispose();
                _caller.Dispose();
                _deadline.Dispose();
            }
        }
    }
}
