#nullable enable
using System;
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
public sealed class WebSocketFailureTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task OpeningFailureReportsUnavailableWithoutSending()
    {
        Exception[] failures =
        [
            new WebSocketException(), new HttpRequestException(), new IOException(), new InvalidOperationException(),
            new ObjectDisposedException("socket"), new CryptographicException(), new TiebaProtocolException("protocol")
        ];
        foreach (var failure in failures)
        {
            var connection = new ControlledWebSocketConnection { OnConnect = _ => Task.FromException(failure) };
            connection.Close.SetResult();
            using var engine = CreateEngine(connection);
            var unavailable = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() =>
                engine.SendAsync(42, [1]).WaitAsync(Deadline));
            Assert.AreSame(failure, unavailable.InnerException);
            Assert.AreEqual(0, connection.SendCount);
            Assert.AreEqual(1, connection.CloseCount);
            Assert.AreEqual(1, connection.DisposeCount);
        }
    }

    [TestMethod]
    public async Task IndependentCancellationDuringConnectSurvivesCleanup()
    {
        var cancellation = new OperationCanceledException(new CancellationToken(true));
        var connection = new ControlledWebSocketConnection { OnConnect = _ => Task.FromException(cancellation) };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(42, [1]);
        await AssertOpeningWaitsForCloseAsync(connection, request);
        var observed = await Assert.ThrowsAsync<OperationCanceledException>(() => request.WaitAsync(Deadline));
        Assert.AreSame(cancellation, observed);
        Assert.AreEqual(cancellation.CancellationToken, observed.CancellationToken);
        Assert.IsTrue(request.IsCanceled);
        Assert.AreEqual(0, connection.SendCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    public async Task ReleaseFailureDuringOpeningCancellationStillTakesPrecedence()
    {
        var release = new IOException("release");
        var connection = new ControlledWebSocketConnection
        {
            OnConnect = _ => Task.FromCanceled(new CancellationToken(true)),
            DisposeFailure = release
        };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(42, [1]);
        await AssertOpeningWaitsForCloseAsync(connection, request);
        Assert.AreSame(release, await Assert.ThrowsExactlyAsync<IOException>(() => request.WaitAsync(Deadline)));
        Assert.IsTrue(request.IsFaulted);
        Assert.AreEqual(0, connection.SendCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task HandshakeFailureDoesNotSendBusinessFrame(bool serverClosed)
    {
        var failure = new IOException("handshake");
        var connection = new ControlledWebSocketConnection
        {
            SendCompletion = serverClosed ? Task.CompletedTask : Task.FromException(failure)
        };
        connection.Close.SetResult();
        using var core = new WebsocketCore(null, new(), new(), connection, TiebaWebSocketOptions.Default, connection);
        var request = core.SendAsync(42, [1]);
        await connection.Sent.Task.WaitAsync(Deadline);
        Assert.AreEqual(1001, connection.LastCommand);
        if (serverClosed) connection.Receive.SetResult(null);
        var unavailable = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() =>
            request.WaitAsync(Deadline));
        var lost = Assert.IsInstanceOfType<TiebaWebSocketConnectionLostException>(unavailable.InnerException);
        if (serverClosed) Assert.IsNull(lost.InnerException);
        else Assert.AreSame(failure, lost.InnerException);
        await connection.Disposed.Task.WaitAsync(Deadline);
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    public async Task RawSendFailureDisconnectsOtherPendingRequestWithSameFailure()
    {
        foreach (var failure in SendFailures())
        {
            var connection = new ControlledWebSocketConnection();
            connection.Close.SetResult();
            using var engine = CreateEngine(connection);
            var pending = engine.SendAsync(41, [1]);
            await connection.Sent.Task.WaitAsync(Deadline);
            connection.SendCompletion = Task.FromException(failure);
            var raw = engine.SendAsync(new WSReq { Cmd = 42, ReqId = 91 });
            var lost = await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
                raw.WaitAsync(Deadline));
            Assert.AreSame(failure, lost.InnerException);
            Assert.AreSame(lost, await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
                pending.WaitAsync(Deadline)));
            Assert.AreEqual(2, connection.SendCount);
            Assert.AreEqual(1, connection.CloseCount);
            Assert.AreEqual(1, connection.DisposeCount);
        }
    }

    [TestMethod]
    public async Task CanceledRawSendKeepsConnectionUsable()
    {
        using var caller = new CancellationTokenSource();
        var connection = new ControlledWebSocketConnection();
        using var engine = CreateEngine(connection);
        await engine.ConnectAsync().WaitAsync(Deadline);
        caller.Cancel();
        var raw = engine.SendAsync(new WSReq { Cmd = 41 }, caller.Token);
        var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => raw.WaitAsync(Deadline));
        Assert.AreEqual(caller.Token, canceled.CancellationToken);
        Assert.IsTrue(raw.IsCanceled);
        await engine.SendAsync(new WSReq { Cmd = 42, Payload = new WSReq.Types.Payload() }).WaitAsync(Deadline);
        CollectionAssert.AreEqual(new byte[] { 8, 0, 0, 0, 42, 0, 0, 0, 0 }, connection.LastFrame);
        Assert.AreEqual(1, connection.ConnectCount);
        Assert.AreEqual(0, connection.CloseCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task UnmappedSendErrorsPropagateWithoutForcedShutdown(bool tracked)
    {
        Exception[] failures = [new TiebaWebSocketConnectionLostException("upstream"), new FormatException()];
        foreach (var failure in failures)
        {
            var connection = new ControlledWebSocketConnection { SendCompletion = Task.FromException(failure) };
            using var engine = CreateEngine(connection);
            Task request = tracked ? engine.SendAsync(42, [1]) : engine.SendAsync(new WSReq { Cmd = 42 });
            var observed = await Assert.ThrowsAsync<Exception>(() => request.WaitAsync(Deadline));
            Assert.AreSame(failure, observed);
            Assert.AreEqual(1, connection.SendCount);
            Assert.AreEqual(0, connection.CloseCount);
        }
    }

    [TestMethod]
    public async Task ReceiveFailureEndsPendingRequestAndPushWithSameCause()
    {
        Exception[] failures = [.. SendFailures(), new ChannelClosedException(), new CryptographicException()];
        foreach (var failure in failures)
            await AssertDisconnectedAsync(connection => connection.Receive.SetException(failure), failure);
    }

    [TestMethod]
    public async Task ServerCloseAfterDispatchIsConnectionLossWithoutReplay()
    {
        var lost = await AssertDisconnectedAsync(connection => connection.Receive.SetResult(null));
        Assert.IsNull(lost.InnerException);
    }

    [TestMethod]
    public async Task MalformedFramesDisconnectWithProtocolOrCompressionCause()
    {
        var shortFrame = await AssertDisconnectedAsync(connection => connection.Receive.SetResult([8, 0]));
        Assert.IsInstanceOfType<TiebaProtocolException>(shortFrame.InnerException);
        var invalidGzip = await AssertDisconnectedAsync(connection =>
            connection.Receive.SetResult([0x48, 0, 0, 0, 42, 0, 0, 0, 91, 1, 2, 3, 4]));
        Assert.IsInstanceOfType<InvalidDataException>(invalidGzip.InnerException);
    }

    [TestMethod]
    public async Task HeartbeatSendFailureEndsPendingRequestAndPushWithSameCause()
    {
        foreach (var failure in SendFailures())
        {
            await AssertDisconnectedAsync(connection =>
            {
                connection.SendCompletion = Task.FromException(failure);
                connection.Heartbeat.SetResult();
            }, failure, heartbeat: true);
        }
    }

    private static async Task AssertOpeningWaitsForCloseAsync(ControlledWebSocketConnection connection, Task request)
    {
        try
        {
            Assert.AreEqual(WebSocketCloseStatus.InternalServerError,
                await connection.Closing.Task.WaitAsync(Deadline, CancellationToken.None));
            Assert.IsFalse(request.IsCompleted);
            Assert.AreEqual(0, connection.DisposeCount);
        }
        finally
        {
            connection.Close.TrySetResult();
        }
    }

    private static Exception[] SendFailures() =>
        [new WebSocketException(), new IOException(), new ObjectDisposedException("socket"), new InvalidOperationException()];

    private static async Task<TiebaWebSocketConnectionLostException> AssertDisconnectedAsync(
        Action<ControlledWebSocketConnection> fail, Exception? cause = null, bool heartbeat = false)
    {
        var connection = new ControlledWebSocketConnection();
        connection.Close.SetResult();
        using var engine = CreateEngine(connection);
        var pending = engine.SendAsync(42, [1]);
        await Task.WhenAll(connection.Sent.Task, connection.Receiving.Task, connection.Delaying.Task).WaitAsync(Deadline);
        await using var reader = engine.ListenAsync().GetAsyncEnumerator();
        var push = reader.MoveNextAsync().AsTask();
        fail(connection);
        var lost = await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            pending.WaitAsync(Deadline));
        if (cause != null) Assert.AreSame(cause, lost.InnerException);
        Assert.AreSame(lost, await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() =>
            push.WaitAsync(Deadline)));
        await connection.Disposed.Task.WaitAsync(Deadline);
        Assert.AreEqual(WebSocketCloseStatus.InternalServerError, await connection.Closing.Task.WaitAsync(Deadline));
        Assert.AreEqual(heartbeat ? 2 : 1, connection.SendCount);
        Assert.AreEqual(heartbeat ? 0 : 42, connection.LastCommand);
        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
        return lost;
    }

    private static TiebaWebSocketEngine CreateEngine(ControlledWebSocketConnection connection)
        => new(() => null, new(), new(), connection, TiebaWebSocketOptions.Default, connection);
}
