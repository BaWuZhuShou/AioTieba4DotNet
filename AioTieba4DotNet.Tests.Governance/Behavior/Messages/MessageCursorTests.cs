#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models.Messages;
using AioTieba4DotNet.Protocols;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Messages;

[TestClass]
public sealed class MessageCursorTests
{
    [TestMethod]
    public void RecordUsesPreviousCursorAfterUpdate()
    {
        var store = new MessageCursorStore();
        store.Initialize([new WsMsgGroupInfo { GroupType = 6, GroupId = 7, LastMessageId = 10 }]);
        store.Update(7, 12);
        Assert.AreEqual(1001L, store.GetRecordId());
        store.Update(7, 14);
        Assert.AreEqual(1201L, store.GetRecordId());
    }

    [TestMethod]
    public async Task ConcurrentInitializationSharesOneLoader()
    {
        var store = new MessageCursorStore();
        var loading = new TaskCompletionSource<IReadOnlyList<WsMsgGroupInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loadCount = 0;

        Task<IReadOnlyList<WsMsgGroupInfo>> Load(CancellationToken token)
        {
            loadCount++;
            return loading.Task;
        }

        var first = store.EnsureInitializedAsync(Load, CancellationToken.None);
        var second = store.EnsureInitializedAsync(Load, CancellationToken.None);
        Assert.IsFalse(first.IsCompleted);
        Assert.IsFalse(second.IsCompleted);
        loading.SetResult([new WsMsgGroupInfo { GroupType = 6, GroupId = 7, LastMessageId = 10 }]);

        await Task.WhenAll(first, second);
        Assert.AreEqual(1, loadCount);
        Assert.AreEqual(1001L, store.GetRecordId());
    }

    [TestMethod]
    public async Task WaitingCallerRetriesAfterLoaderFails()
    {
        var store = new MessageCursorStore();
        var loading = new TaskCompletionSource<IReadOnlyList<WsMsgGroupInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = store.EnsureInitializedAsync(_ => loading.Task, CancellationToken.None);
        var second = store.EnsureInitializedAsync(_ => Task.FromResult<IReadOnlyList<WsMsgGroupInfo>>(
            [new WsMsgGroupInfo { GroupType = 6, GroupId = 8, LastMessageId = 15 }]), CancellationToken.None);
        Assert.IsFalse(second.IsCompleted);

        var failure = new TiebaProtocolException("load failed");
        loading.SetException(failure);
        Assert.AreSame(failure, await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => first));
        await second;
        Assert.AreEqual(8L, store.PrivateGroupId);
        Assert.AreEqual(1501L, store.GetRecordId());
    }

    [TestMethod]
    public async Task CanceledWaiterDoesNotReplaceOrInvalidateLoadedGroups()
    {
        var store = new MessageCursorStore();
        var loading = new TaskCompletionSource<IReadOnlyList<WsMsgGroupInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var first = store.EnsureInitializedAsync(_ => loading.Task, CancellationToken.None);
        var waiter = store.EnsureInitializedAsync(_ => throw new AssertFailedException(), cancellation.Token);
        Assert.IsFalse(waiter.IsCompleted);
        await cancellation.CancelAsync();
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => waiter);
        Assert.AreEqual(cancellation.Token, error.CancellationToken);

        loading.SetResult([new WsMsgGroupInfo { GroupType = 6, GroupId = 7, LastMessageId = 10 }]);
        await first;
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            store.EnsureInitializedAsync(_ => throw new AssertFailedException(), cancellation.Token));
        await store.EnsureInitializedAsync(_ => throw new AssertFailedException(), CancellationToken.None);
        Assert.AreEqual(1001L, store.GetRecordId());
    }

    [TestMethod]
    public void NonPrivateGroupsCannotSupplyRecordId()
    {
        var store = new MessageCursorStore();
        store.Initialize([new WsMsgGroupInfo { GroupType = 1, GroupId = 7, LastMessageId = 10 }]);

        Assert.ThrowsExactly<TiebaProtocolException>(() => store.GetRecordId());
    }

    [TestMethod]
    public void ZeroIdsDoNotInsertOrAdvanceCursors()
    {
        var store = new MessageCursorStore();
        store.Initialize([new WsMsgGroupInfo { GroupType = 6, GroupId = 7, LastMessageId = 10 }]);
        store.Update(7, 12);
        store.Update(7, 0);
        store.Update(0, 15);

        Assert.AreEqual(0L, store.GetLastMessageId(0));
        Assert.AreEqual(1001L, store.GetRecordId());
        store.Update(7, 14);
        Assert.AreEqual(1201L, store.GetRecordId());
    }

    [TestMethod]
    public void RecordIdOverflowIsChecked()
    {
        var store = new MessageCursorStore();
        store.Initialize([new WsMsgGroupInfo { GroupType = 6, GroupId = 7, LastMessageId = long.MaxValue }]);

        Assert.ThrowsExactly<OverflowException>(() => store.GetRecordId());
    }
}
