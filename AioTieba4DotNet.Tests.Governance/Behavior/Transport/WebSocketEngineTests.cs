#nullable enable
using System;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class WebSocketEngineTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task HandshakePrecedesBusinessSend()
    {
        var connection = new ControlledWebSocketConnection();
        using var core = new WebsocketCore(null, new(), new(), connection, TiebaWebSocketOptions.Default, connection);
        var request = core.SendAsync(new WSReq
        {
            Cmd = 42, ReqId = 91, Payload = new WSReq.Types.Payload { Data = ByteString.CopyFrom(7, 8) }
        });
        await connection.Sent.Task.WaitAsync(Deadline);
        var commands = new int[2];
        commands[0] = connection.LastCommand;
        Assert.AreEqual(1001, commands[0]);
        Assert.AreEqual(0x08, connection.LastFrame[0]);
        Assert.IsNotNull(core.Account);
        Assert.IsFalse(request.IsCompleted);
        Assert.AreEqual(1, connection.SendCount);

        connection.Receive.SetResult(Reply(1001, connection.LastRequestId));
        await request.WaitAsync(Deadline);
        commands[1] = connection.LastCommand;
        Assert.AreEqual(42, commands[1]);
        Assert.AreEqual(2, connection.SendCount);
        Assert.AreEqual(0x88, connection.LastFrame[0]);
        var (payload, _, id) = core.ParseWsBytes(connection.LastFrame);
        Assert.AreEqual(91, id);
        CollectionAssert.AreEqual(new byte[] { 7, 8 }, payload);
    }

    [TestMethod]
    public async Task UnknownResponseBecomesPush()
    {
        var connection = new ControlledWebSocketConnection();
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(42, [2]);
        await connection.Sent.Task.WaitAsync(Deadline);
        var id = connection.LastRequestId;
        await using var reader = engine.ListenAsync().GetAsyncEnumerator();
        connection.Receive.SetResult(Reply(42, 92, 3));
        Assert.IsTrue(await reader.MoveNextAsync().AsTask().WaitAsync(Deadline));
        var push = reader.Current;
        Assert.AreEqual(92, push.ReqId);
        Assert.AreEqual(42, push.Cmd);
        CollectionAssert.AreEqual(new byte[] { 3 }, push.Payload.Data.ToByteArray());
        Assert.IsFalse(request.IsCompleted);
        await connection.SubsequentFrames.Writer.WriteAsync(Reply(42, id, 4));
        Assert.AreEqual(id, (await request.WaitAsync(Deadline)).ReqId);
    }

    [TestMethod]
    public async Task ReassembledPushLargerThanTwoReceiveBuffersArrivesIntact()
    {
        // 适配器交给引擎的是整帧。标记落在两次 4096 字节读取的边界两侧。
        var payload = new byte[8192];
        payload[4086] = 11;
        payload[4087] = 12;
        payload[8182] = 21;
        payload[8183] = 22;
        payload[^1] = 23;
        var connection = new ControlledWebSocketConnection(Reply(43, 0, payload));
        using var engine = CreateEngine(connection);
        await using var reader = engine.ListenAsync().GetAsyncEnumerator();
        Assert.IsTrue(await reader.MoveNextAsync().AsTask().WaitAsync(Deadline));
        Assert.AreEqual(43, reader.Current.Cmd);
        Assert.AreEqual(0, reader.Current.ReqId);
        CollectionAssert.AreEqual(payload, reader.Current.Payload.Data.ToByteArray());
        Assert.AreEqual(0, connection.SendCount);
    }

    [TestMethod]
    public async Task OpenSocketCanBeReusedWhileHandshakeIsAwaitingItsReply()
    {
        var connection = new ControlledWebSocketConnection();
        var account = new Account();
        using var engine = new TiebaWebSocketEngine(() => account, new(), new(), connection,
            TiebaWebSocketOptions.Default, connection);
        var opening = engine.ConnectAsync();
        await connection.Sent.Task.WaitAsync(Deadline);
        Assert.AreEqual(1001, connection.LastCommand);
        var handshakeId = connection.LastRequestId;

        // 固定现有快速路径。连接已打开，另一调用可以在握手回复前复用。
        await engine.SendAsync(new WSReq { Cmd = 43, ReqId = 93 }).WaitAsync(Deadline);
        Assert.AreEqual(43, connection.LastCommand);
        Assert.AreEqual(93, connection.LastRequestId);
        Assert.IsFalse(opening.IsCompleted);
        Assert.IsFalse(connection.Delaying.Task.IsCompleted);
        connection.Receive.SetResult(Reply(1001, handshakeId));
        await Task.WhenAll(opening, connection.Delaying.Task).WaitAsync(Deadline);
        Assert.AreEqual(1, connection.ConnectCount);
        Assert.AreEqual(2, connection.SendCount);
    }

    [TestMethod]
    public async Task QueuedConnectReusesSocketOpenedByFirstCaller()
    {
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { OnConnect = token => resume.Task.WaitAsync(token) };
        using var engine = CreateEngine(connection);
        var opening = engine.ConnectAsync();
        await connection.Connecting.Task.WaitAsync(Deadline);
        var queued = engine.ConnectAsync();
        Assert.IsFalse(queued.IsCompleted);
        resume.SetResult();
        await Task.WhenAll(opening, queued).WaitAsync(Deadline);
        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(1, connection.ConnectCount);
        Assert.AreEqual(0, connection.SendCount);
    }

    [TestMethod]
    public async Task StaleConnectionIsRetiredBeforeSendingOnReplacement()
    {
        var old = new ControlledWebSocketConnection();
        var replacement = new ControlledWebSocketConnection();
        using var engine = new TiebaWebSocketEngine(() => null, new(), new(), new TwoConnections(old, replacement),
            TiebaWebSocketOptions.Default, replacement);
        var pending = engine.SendAsync(41, [1]);
        await old.Sent.Task.WaitAsync(Deadline);
        old.Abort();
        var next = engine.SendAsync(new WSReq { Cmd = 42, ReqId = 91 });
        Assert.AreEqual(WebSocketCloseStatus.InternalServerError, await old.Closing.Task.WaitAsync(Deadline));
        Assert.AreEqual(0, replacement.CreateCount);
        old.Close.SetResult();
        await next.WaitAsync(Deadline);
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => pending.WaitAsync(Deadline));
        Assert.AreEqual(1, old.DisposeCount);
        Assert.AreEqual(1, old.SendCount);
        Assert.AreEqual(1, replacement.SendCount);
        CollectionAssert.AreEqual(new byte[] { 8, 0, 0, 0, 42, 0, 0, 0, 91 }, replacement.LastFrame);
    }

    [TestMethod]
    public async Task SocketLostImmediatelyAfterConnectIsUnavailableBeforeDispatch()
    {
        var connection = new ControlledWebSocketConnection();
        connection.OnReadState = connection.Abort;
        using var engine = CreateEngine(connection);
        await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() =>
            engine.SendAsync(42, [1]).WaitAsync(Deadline));
        Assert.AreEqual(1, connection.ConnectCount);
        Assert.AreEqual(0, connection.SendCount);
        Assert.AreEqual(0, connection.CloseCount);
    }

    [TestMethod]
    public async Task OutOfOrderRepliesMatchRequestIdAndCanceledReplyBecomesPush()
    {
        var connection = new ControlledWebSocketConnection();
        using var engine = CreateEngine(connection);
        using var caller = new CancellationTokenSource();
        var first = engine.SendAsync(42, [1]);
        await connection.Sent.Task.WaitAsync(Deadline);
        var firstId = connection.LastRequestId;
        var second = engine.SendAsync(42, [2]);
        await connection.SecondSent.Task.WaitAsync(Deadline);
        var secondId = connection.LastRequestId;
        Assert.AreNotEqual(firstId, secondId);
        connection.Receive.SetResult(Reply(42, secondId, 22));
        var secondReply = await second.WaitAsync(Deadline);
        Assert.AreEqual(secondId, secondReply.ReqId);
        Assert.AreEqual(ByteString.CopyFrom(22), secondReply.Payload.Data);
        Assert.IsFalse(first.IsCompleted);
        await connection.SubsequentFrames.Writer.WriteAsync(Reply(42, firstId, 11));
        Assert.AreEqual(ByteString.CopyFrom(11), (await first.WaitAsync(Deadline)).Payload.Data);

        var canceled = engine.SendAsync(42, [3], cancellationToken: caller.Token);
        var lateId = connection.LastRequestId;
        caller.Cancel();
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => canceled.WaitAsync(Deadline));
        Assert.AreEqual(caller.Token, error.CancellationToken);
        await connection.SubsequentFrames.Writer.WriteAsync(Reply(42, lateId, 33));
        await using var reader = engine.ListenAsync().GetAsyncEnumerator();
        Assert.IsTrue(await reader.MoveNextAsync().AsTask().WaitAsync(Deadline));
        Assert.AreEqual(lateId, reader.Current.ReqId);
        Assert.AreEqual(ByteString.CopyFrom(33), reader.Current.Payload.Data);
        Assert.AreEqual(3, connection.SendCount);
    }

    [TestMethod]
    public async Task HeartbeatInFlightFinishesBeforeCloseWithoutStartingAnotherSend()
    {
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = sent.Task };
        using var engine = CreateEngine(connection);
        await engine.ConnectAsync().WaitAsync(Deadline);
        await connection.Delaying.Task.WaitAsync(Deadline);
        Assert.AreEqual(0, connection.SendCount);
        connection.Heartbeat.SetResult();
        await connection.Sent.Task.WaitAsync(Deadline);
        CollectionAssert.AreEqual(new byte[] { 8, 0, 0, 0, 0, 0, 0, 0, 0 }, connection.LastFrame);
        connection.Close.SetResult();
        var closing = engine.CloseAsync();
        await connection.CloseCompleted.Task.WaitAsync(Deadline);
        Assert.IsFalse(closing.IsCompleted);
        sent.SetResult();
        await closing.WaitAsync(Deadline);
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    public async Task SystemDelayHonorsCancellationWhileWaiting()
    {
        using var caller = new CancellationTokenSource();
        var delay = SystemTiebaWebSocketDelayStrategy.Instance.DelayAsync(Timeout.InfiniteTimeSpan, caller.Token);
        Assert.IsFalse(delay.IsCompleted);
        caller.Cancel();
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => delay.WaitAsync(Deadline));
        Assert.AreEqual(caller.Token, error.CancellationToken);
    }

    private sealed class TwoConnections(ControlledWebSocketConnection first, ControlledWebSocketConnection second)
        : ITiebaWebSocketConnectionFactory
    {
        public ITiebaWebSocketConnection CreateConnection()
            => first.CreateCount == 0 ? first.CreateConnection() : second.CreateConnection();
    }

    private static byte[] Reply(int command, int id, params byte[] payload)
        => new TiebaWebSocketFrameCodec().Pack(payload, command, id, null);

    private static TiebaWebSocketEngine CreateEngine(ControlledWebSocketConnection connection)
        => new(() => null, new(), new(), connection, TiebaWebSocketOptions.Default, connection);
}
