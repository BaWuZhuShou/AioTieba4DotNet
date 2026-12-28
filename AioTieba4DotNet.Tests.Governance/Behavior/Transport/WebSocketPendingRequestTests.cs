#nullable enable
using System;
using System.IO;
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
public sealed class WebSocketPendingRequestTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ShutdownHonorsCancellationBeforeCallbackRuns(bool dispose)
    {
        using var caller = new CancellationTokenSource();
        var connection = new ControlledWebSocketConnection();
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(61, [1], cancellationToken: caller.Token);
        var other = engine.SendAsync(62, [2]);
        await connection.SecondSent.Task.WaitAsync(Timeout);

        await PausedCancellation.RunAsync(caller, async () =>
        {
            Assert.IsFalse(request.IsCompleted);
            if (dispose) engine.Dispose();
            else
            {
                var closing = engine.CloseAsync();
                try
                {
                    await connection.Closing.Task.WaitAsync(Timeout);
                    Assert.IsFalse(other.IsCompleted);
                }
                finally
                {
                    connection.Close.TrySetResult();
                    await closing.WaitAsync(Timeout);
                }
            }

            await AssertCanceledAsync(request, caller.Token);
            await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => other.WaitAsync(Timeout));
        });

        Assert.AreEqual(2, connection.SendCount);
        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(dispose ? 0 : 1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SendFailureDuringCloseHonorsCancellationBeforeCallbackRuns(bool transportFailure)
    {
        using var caller = new CancellationTokenSource();
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(61, [1], cancellationToken: caller.Token);
        var other = engine.SendAsync(62, [2]);
        await connection.SecondSent.Task.WaitAsync(Timeout);

        await PausedCancellation.RunAsync(caller, async () =>
        {
            var closing = engine.CloseAsync();
            try
            {
                await connection.Closing.Task.WaitAsync(Timeout);
                Exception failure = transportFailure ? new IOException("send") : new FormatException("send");
                send.SetException(failure);
                if (transportFailure)
                {
                    var lost = await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(
                        () => other.WaitAsync(Timeout));
                    Assert.AreSame(failure, lost.InnerException);
                }
                else
                {
                    Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<FormatException>(
                        () => other.WaitAsync(Timeout)));
                }

                await AssertCanceledAsync(request, caller.Token);
                Assert.IsFalse(closing.IsCompleted);
                Assert.AreEqual(0, connection.DisposeCount);
            }
            finally
            {
                connection.Close.TrySetResult();
                await closing.WaitAsync(Timeout);
            }
        });

        Assert.AreEqual(2, connection.SendCount);
        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    public async Task ReplyStillWinsBeforeCallbackRuns()
    {
        using var caller = new CancellationTokenSource();
        var connection = new ControlledWebSocketConnection();
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(61, [1], cancellationToken: caller.Token);
        await connection.Sent.Task.WaitAsync(Timeout);
        var id = connection.LastRequestId;
        await PausedCancellation.RunAsync(caller, async () =>
        {
            connection.Receive.SetResult(new TiebaWebSocketFrameCodec().Pack([7], 61, id, null));
            var response = await request.WaitAsync(Timeout);
            Assert.AreEqual(id, response.ReqId);
            CollectionAssert.AreEqual(new byte[] { 7 }, response.Payload.Data.ToByteArray());
        });
        Assert.IsTrue(request.IsCompletedSuccessfully);
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(0, connection.CloseCount);
    }

    [TestMethod]
    public async Task IndependentSendFailureOutsideShutdownStillWinsBeforeCallbackRuns()
    {
        using var caller = new CancellationTokenSource();
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { SendCompletion = send.Task };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(61, [1], cancellationToken: caller.Token);
        await connection.Sent.Task.WaitAsync(Timeout);
        await PausedCancellation.RunAsync(caller, async () =>
        {
            var failure = new FormatException("send");
            send.SetException(failure);
            Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<FormatException>(() => request.WaitAsync(Timeout)));
        });
        Assert.AreEqual(0, connection.DisposeCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(1, connection.SendCount);
    }

    [TestMethod]
    public async Task ReusedIdIgnoresCancellationAndFailedSendFromPreviousRequest()
    {
        var router = new TiebaWebSocketMessageRouter();
        using var caller = new CancellationTokenSource();
        var first = router.RegisterPending(61, caller.Token);
        using var registration = first.Registration;
        var reply = new WSRes { Cmd = 1, ReqId = 61 };
        Assert.IsTrue(router.TryCompletePending(reply));
        Assert.AreSame(reply, await first.Task.WaitAsync(Timeout));

        var second = router.RegisterPending(61);
        Assert.ThrowsExactly<InvalidOperationException>(() => router.RegisterPending(61));
        caller.Cancel();
        Assert.IsFalse(router.TryRemovePending(61, first.Task));
        Assert.IsFalse(second.Task.IsCompleted);
        var nextReply = new WSRes { Cmd = 2, ReqId = 61 };
        Assert.IsTrue(router.TryCompletePending(nextReply));
        Assert.AreSame(nextReply, await second.Task.WaitAsync(Timeout));
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public async Task CancellationOrDisposeDuringPackingPreventsSend(bool cancel, bool dispose)
    {
        using var caller = new CancellationTokenSource();
        using var resume = new ManualResetEventSlim();
        var packing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection();
        var holdPacking = false;
        using var engine = new TiebaWebSocketEngine(GetAccount, new(), new(), connection,
            TiebaWebSocketOptions.Default, connection);
        await engine.ConnectAsync().WaitAsync(Timeout);
        holdPacking = true;
        var request = Task.Run(() => engine.SendAsync(61, [1], cancellationToken: caller.Token));
        try
        {
            await packing.Task.WaitAsync(Timeout);
            if (cancel) caller.Cancel();
            if (dispose) engine.Dispose();
        }
        finally
        {
            resume.Set();
        }

        if (cancel)
        {
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => request.WaitAsync(Timeout));
            Assert.AreEqual(caller.Token, error.CancellationToken);
            Assert.IsTrue(request.IsCanceled);
        }
        else
        {
            await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => request.WaitAsync(Timeout));
        }

        Assert.AreEqual(0, connection.SendCount);
        Assert.AreEqual(0, connection.CloseCount);
        Assert.AreEqual(dispose ? 1 : 0, connection.DisposeCount);

        Account? GetAccount()
        {
            if (!holdPacking) return null;
            packing.TrySetResult();
            if (!resume.Wait(Timeout)) throw new TimeoutException();
            return null;
        }
    }

    [TestMethod]
    public async Task PackingFailureDoesNotLeaveAResponseWaiter()
    {
        var connection = new ControlledWebSocketConnection();
        var failure = new FormatException("account");
        var failPacking = false;
        using var engine = new TiebaWebSocketEngine(() => failPacking ? throw failure : null,
            new(), new(), connection, TiebaWebSocketOptions.Default, connection);
        var first = engine.SendAsync(60, [1]);
        await connection.Sent.Task.WaitAsync(Timeout);
        // 从已发出的相邻帧取得序号，失败的打包本身不会发帧。
        var rejectedId = connection.LastRequestId + 1;
        failPacking = true;
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<FormatException>(() =>
            engine.SendAsync(61, [2]).WaitAsync(Timeout)));
        failPacking = false;
        Assert.IsFalse(first.IsCompleted);

        await AssertUnclaimedReplyAsync(engine, connection, rejectedId);
        await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => first.WaitAsync(Timeout));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task IndependentSendFailureLeavesLateReplyForPushReader(bool canceled)
    {
        using var caller = new CancellationTokenSource();
        var token = new CancellationToken(true);
        var failure = new FormatException("send");
        var connection = new ControlledWebSocketConnection
        {
            SendCompletion = canceled ? Task.FromCanceled(token) : Task.FromException(failure)
        };
        using var engine = CreateEngine(connection);
        var request = engine.SendAsync(61, [2], cancellationToken: caller.Token);
        await connection.Sent.Task.WaitAsync(Timeout);
        if (canceled)
        {
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => request.WaitAsync(Timeout));
            Assert.AreEqual(token, error.CancellationToken);
            Assert.IsTrue(request.IsCanceled);
        }
        else
        {
            Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<FormatException>(() => request.WaitAsync(Timeout)));
        }

        Assert.IsFalse(caller.IsCancellationRequested);
        await AssertUnclaimedReplyAsync(engine, connection, connection.LastRequestId);
    }

    private static TiebaWebSocketEngine CreateEngine(ControlledWebSocketConnection connection)
        => new(() => null, new(), new(), connection, TiebaWebSocketOptions.Default, connection);

    private static async Task AssertCanceledAsync(Task request, CancellationToken caller)
    {
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            request.WaitAsync(Timeout, CancellationToken.None));
        Assert.IsTrue(request.IsCanceled);
        Assert.AreEqual(caller, error.CancellationToken);
    }

    private static async Task AssertUnclaimedReplyAsync(TiebaWebSocketEngine engine,
        ControlledWebSocketConnection connection, int id)
    {
        await using var reader = engine.ListenAsync(CancellationToken.None).GetAsyncEnumerator(CancellationToken.None);
        var push = reader.MoveNextAsync().AsTask();
        connection.Receive.SetResult(new TiebaWebSocketFrameCodec().Pack([7, 8], 61, id, null));
        await connection.ReadingNextFrame.Task.WaitAsync(Timeout, CancellationToken.None);
        connection.Close.SetResult();
        await engine.CloseAsync(CancellationToken.None).WaitAsync(Timeout, CancellationToken.None);

        Assert.IsTrue(await push.WaitAsync(Timeout, CancellationToken.None));
        Assert.AreEqual(61, reader.Current.Cmd);
        Assert.AreEqual(id, reader.Current.ReqId);
        CollectionAssert.AreEqual(new byte[] { 7, 8 }, reader.Current.Payload.Data.ToByteArray());
        Assert.IsFalse(await reader.MoveNextAsync().AsTask().WaitAsync(Timeout, CancellationToken.None));
        Assert.AreEqual(1, connection.SendCount);
        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }
}
