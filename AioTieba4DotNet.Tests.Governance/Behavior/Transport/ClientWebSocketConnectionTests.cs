#nullable enable
using System;
using System.Buffers;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class ClientWebSocketConnectionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task FragmentedMessageThenClose()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        var token = deadline.Token;
        using var peer = new LoopbackWebSocketPeer();
        using var connection = peer.CreateConnection();
        Assert.AreEqual(WebSocketState.None, connection.State);
        await peer.ConnectAsync(connection, token);
        Assert.AreEqual(WebSocketState.Open, connection.State);
        Assert.AreEqual("chat", peer.Socket.SubProtocol);
        Assert.AreEqual("chat", peer.Headers["Sec-WebSocket-Protocol"]);
        Assert.AreEqual("im_version=2.3", peer.Headers["Sec-WebSocket-Extensions"]);
        Assert.AreEqual("gzip", peer.Headers["Accept-Encoding"]);

        var expected = Enumerable.Range(0, 6341).Select(i => (byte)(i % 251)).ToArray();
        await peer.Socket.SendAsync(expected.AsMemory(0, 5123), WebSocketMessageType.Binary, false, token);
        await peer.Socket.SendAsync(expected.AsMemory(5123), WebSocketMessageType.Binary, true, token);
        CollectionAssert.AreEqual(expected, await connection.ReceiveAsync(token));

        await peer.Socket.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, "restart", token);
        Assert.IsNull(await connection.ReceiveAsync(token));
        var reply = await peer.Socket.ReceiveAsync(new byte[1], token);
        Assert.AreEqual(WebSocketMessageType.Close, reply.MessageType);
        Assert.AreEqual(WebSocketCloseStatus.NormalClosure, reply.CloseStatus);
        Assert.IsEmpty(reply.CloseStatusDescription!);
        Assert.AreEqual(WebSocketState.Closed, connection.State);
    }

    [TestMethod]
    public async Task ClientCloseSendsRequestedStatusAndCanBeRepeated()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        var token = deadline.Token;
        using var peer = new LoopbackWebSocketPeer();
        using var connection = peer.CreateConnection();
        await peer.ConnectAsync(connection, token);

        var closing = connection.CloseAsync(WebSocketCloseStatus.PolicyViolation, "fixture policy", token);
        var request = await peer.Socket.ReceiveAsync(new byte[1], token);
        Assert.IsFalse(closing.IsCompleted);
        await peer.Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, token);
        await closing;
        Assert.AreEqual(WebSocketMessageType.Close, request.MessageType);
        Assert.AreEqual(WebSocketCloseStatus.PolicyViolation, request.CloseStatus);
        Assert.AreEqual("fixture policy", request.CloseStatusDescription);
        await connection.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, token);
        Assert.AreEqual(WebSocketState.Closed, connection.State);
    }

    [TestMethod]
    public async Task QueuedBinarySendFollowsHolderAfterAnotherWaiterCancels()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        var token = deadline.Token;
        using var peer = new LoopbackWebSocketPeer();
        using var connection = peer.CreateConnection();
        await peer.ConnectAsync(connection, token);
        using var caller = new CancellationTokenSource();
        using var memory = new PausedPayload([0x41]);
        var holder = Task.Run(() => connection.SendAsync(memory.Payload, token), token);
        try
        {
            await memory.Reading.Task.WaitAsync(token);
            var canceled = connection.SendAsync(new byte[] { 0xcc }, caller.Token);
            var queued = connection.SendAsync(new byte[] { 0x83 }, token);
            caller.Cancel();
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => canceled.WaitAsync(token));
            Assert.AreEqual(caller.Token, error.CancellationToken);
            Assert.IsFalse(holder.IsCompleted);
            Assert.IsFalse(queued.IsCompleted);
            memory.Resume.Set();
            await Task.WhenAll(holder, queued).WaitAsync(token);

            foreach (var expected in new byte[] { 0x41, 0x83 })
            {
                var buffer = new byte[1];
                var message = await peer.Socket.ReceiveAsync(buffer, token);
                Assert.AreEqual(WebSocketMessageType.Binary, message.MessageType);
                Assert.IsTrue(message.EndOfMessage);
                Assert.AreEqual(1, message.Count);
                Assert.AreEqual(expected, buffer[0]);
            }
        }
        finally
        {
            memory.Resume.Set();
            await holder.WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    [TestMethod]
    public async Task DisposeWakesQueuedSendsWithoutInvalidatingHolderRelease()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var peer = new LoopbackWebSocketPeer();
        using var connection = peer.CreateConnection();
        await peer.ConnectAsync(connection, deadline.Token);
        using var caller = new CancellationTokenSource();
        using var memory = new PausedPayload();
        var holder = Task.Run(() => connection.SendAsync(memory.Payload, CancellationToken.None));
        try
        {
            await memory.Reading.Task.WaitAsync(deadline.Token);
            var queued = connection.SendAsync(new byte[] { 1 }, CancellationToken.None);
            var canceled = connection.SendAsync(new byte[] { 2 }, caller.Token);
            Assert.IsFalse(queued.IsCompleted);
            Assert.IsFalse(canceled.IsCompleted);
            caller.Cancel();
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => canceled.WaitAsync(deadline.Token));
            Assert.AreEqual(caller.Token, error.CancellationToken);

            connection.Dispose();
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => queued.WaitAsync(deadline.Token));
            Assert.IsFalse(holder.IsCompleted);
        }
        finally
        {
            memory.Resume.Set();
            await holder.WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            Assert.IsTrue(holder.IsCompleted);
        }

        var failure = await Assert.ThrowsExactlyAsync<WebSocketException>(() => holder.WaitAsync(Timeout));
        Assert.AreSame(memory.Failure, failure.InnerException);
    }

    // 进入 ClientWebSocket 取帧数据时，适配器已经取得发送锁。
    private sealed class PausedPayload(byte[]? bytes = null) : MemoryManager<byte>
    {
        internal TaskCompletionSource Reading { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ManualResetEventSlim Resume { get; } = new();
        internal InvalidDataException Failure { get; } = new("payload");
        internal ReadOnlyMemory<byte> Payload => CreateMemory(1);

        public override Span<byte> GetSpan()
        {
            Reading.TrySetResult();
            if (!Resume.Wait(Timeout)) throw new TimeoutException();
            if (bytes is null) throw Failure;
            return bytes;
        }

        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();
        public override void Unpin() => throw new NotSupportedException();
        protected override void Dispose(bool disposing) => Resume.Dispose();
    }
}
