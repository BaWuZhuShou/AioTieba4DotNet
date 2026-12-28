#nullable enable
using System;
using System.Buffers;
using System.IO;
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
    public async Task DisposeWakesQueuedSendsWithoutInvalidatingHolderRelease()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var peer = new LoopbackWebSocketPeer();
        using var connection = new ClientWebSocketConnection(peer.Options);
        var accepting = peer.AcceptAsync(deadline.Token);
        await connection.ConnectAsync(deadline.Token);
        using var server = await accepting;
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
    private sealed class PausedPayload : MemoryManager<byte>
    {
        internal TaskCompletionSource Reading { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ManualResetEventSlim Resume { get; } = new();
        internal InvalidDataException Failure { get; } = new("payload");
        internal ReadOnlyMemory<byte> Payload => CreateMemory(1);

        public override Span<byte> GetSpan()
        {
            Reading.TrySetResult();
            if (!Resume.Wait(Timeout)) throw new TimeoutException();
            throw Failure;
        }

        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();
        public override void Unpin() => throw new NotSupportedException();
        protected override void Dispose(bool disposing) => Resume.Dispose();
    }
}
