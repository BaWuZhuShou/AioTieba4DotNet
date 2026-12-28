#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Session.TiebaSessionResourceState;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Session;

[TestClass]
public sealed class SessionTransitionTests
{
    private static readonly TimeSpan BarrierTimeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    [DataRow("client", "sample", true)]
    [DataRow("client", " ", false)]
    [DataRow(null, "sample", false)]
    public void AccountSnapshotRequiresBothIdentifiers(string? clientId, string? sampleId, bool ready)
    {
        var account = new AioTieba4DotNet.Session.Account(new string('b', 192))
        {
            Tbs = "token", ZId = "zid", ClientId = clientId, SampleId = sampleId
        };

        var snapshot = TiebaSessionState.FromAccount(account);
        Assert.AreEqual(new TiebaSessionState(TiebaSessionKind.Authenticated, Ready, "token",
            ready ? Ready : Pending, clientId, sampleId, Ready, "zid", Pending), snapshot);
    }

    [TestMethod]
    public async Task InvalidTbsDoesNotPublishReady()
    {
        var loads = 0;
        using var session = CreateSession(loadTbs: _ => Task.FromResult(++loads == 1 ? "  " : "retry-token"));
        var before = session.CurrentState;
        Assert.AreEqual(Pending, before.TbsState);

        var error = await Assert.ThrowsExactlyAsync<TiebaConfigurationException>(
            () => session.EnsureTbsAsync("load").WaitAsync(BarrierTimeout));
        Assert.Contains("load", error.Message);
        Assert.Contains("Tbs", error.Message);
        Assert.ThrowsExactly<TiebaConfigurationException>(() => session.UpdateTbs(" "));
        Assert.AreEqual(before, session.CurrentState);
        Assert.IsNull(session.HttpCore.Account!.Tbs);

        Assert.AreEqual("retry-token", await session.EnsureTbsAsync("retry").WaitAsync(BarrierTimeout));
        Assert.AreEqual(before with { TbsState = Ready, Tbs = "retry-token" }, session.CurrentState);
        Assert.AreEqual("retry-token", session.HttpCore.Account.Tbs);
        Assert.AreEqual(2, loads);
    }

    [TestMethod]
    public async Task EnsureTbsValidatesNameThenCancellationBeforeCredentials()
    {
        using var guest = new TiebaClientSession(new TiebaOptions(), new SessionStateNoOpHttpCore(),
            new SessionStateRecordingWsCore(), _ => throw new AssertFailedException());
        var cancelled = new CancellationToken(canceled: true);
        var invalid = guest.EnsureTbsAsync(" ", cancelled);
        var preCancelled = guest.EnsureTbsAsync("guest", cancelled);
        var anonymous = guest.EnsureTbsAsync("guest");

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => invalid);
        var cancellation = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => preCancelled);
        Assert.AreEqual(cancelled, cancellation.CancellationToken);
        Assert.IsTrue(preCancelled.IsCanceled);
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => anonymous);
        Assert.AreEqual(Unavailable, guest.CurrentState.TbsState);
    }

    [TestMethod]
    public async Task ConcurrentReadersShareInitialization()
    {
        var loading = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        using var session = CreateSession(loadTbs: _ =>
        {
            Interlocked.Increment(ref loads);
            return loading.Task;
        });
        using var independent = new TiebaClientSession(new TiebaOptions { Bduss = new string('a', 192) },
            new SessionStateNoOpHttpCore(), new SessionStateRecordingWsCore(), _ => Task.FromResult("second-token"));
        var first = session.EnsureTbsAsync("first");
        var second = session.EnsureTbsAsync("second");
        try
        {
            Assert.AreEqual(Initializing, session.CurrentState.TbsState);
            Assert.AreEqual(1, loads);
            Assert.IsFalse(first.IsCompleted);
            Assert.IsFalse(second.IsCompleted);
            Assert.AreEqual("second-token", await independent.EnsureTbsAsync("other").WaitAsync(BarrierTimeout));
            independent.UpdateTbs("updated-token");
            Assert.IsNull(session.HttpCore.Account!.Tbs);
            Assert.AreEqual(Initializing, session.CurrentState.TbsState);
        }
        finally
        {
            loading.SetResult("first-token");
            await Task.WhenAll(first, second).WaitAsync(BarrierTimeout);
        }

        Assert.AreEqual("first-token", await first);
        Assert.AreSame(await first, await second);
        Assert.AreSame(await first, await session.EnsureTbsAsync("cached").WaitAsync(BarrierTimeout));
        Assert.AreEqual(1, loads);
        Assert.AreEqual("updated-token", independent.CurrentState.Tbs);
        Assert.AreEqual("updated-token", independent.HttpCore.Account!.Tbs);
        Assert.AreEqual("first-token", session.CurrentState.Tbs);
    }

    [TestMethod]
    public async Task CancelledTbsWaiterDoesNotInterruptSharedLoad()
    {
        var loading = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        using var session = CreateSession(loadTbs: _ =>
        {
            loads++;
            return loading.Task;
        });
        var before = session.CurrentState;
        var first = session.EnsureTbsAsync("first");
        var other = session.EnsureTbsAsync("other");
        Assert.IsFalse(other.IsCompleted);

        await CancelWaiterAsync(session, before with { TbsState = Initializing }, first,
            token => session.EnsureTbsAsync("waiter", token), () => loading.SetResult("loaded"));

        Assert.AreEqual("loaded", await first);
        Assert.AreEqual("loaded", await other.WaitAsync(BarrierTimeout));
        Assert.AreEqual("loaded", await session.EnsureTbsAsync("cached").WaitAsync(BarrierTimeout));
        Assert.AreEqual(1, loads);
        Assert.AreEqual(before with { TbsState = Ready, Tbs = "loaded" }, session.CurrentState);
        Assert.AreEqual("loaded", session.HttpCore.Account!.Tbs);
    }

    [TestMethod]
    public async Task CancelledRefreshWaiterPreservesPreviousTokenUntilRefreshCompletes()
    {
        var loading = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        using var session = CreateSession(loadTbs: _ => ++loads == 1 ? loading.Task : Task.FromResult("next"));
        session.UpdateTbs("before");
        var before = session.CurrentState;
        var first = session.RefreshTbsAsync("first");

        await CancelWaiterAsync(session, before with { TbsState = Initializing }, first,
            token => session.RefreshTbsAsync("waiter", token), () => loading.SetResult("refreshed"));

        Assert.AreEqual("refreshed", await first);
        Assert.AreEqual(before with { Tbs = "refreshed" }, session.CurrentState);
        Assert.AreEqual("next", await session.RefreshTbsAsync("next").WaitAsync(BarrierTimeout));
        Assert.AreEqual(2, loads);
        Assert.AreEqual(before with { Tbs = "next" }, session.CurrentState);
    }

    [TestMethod]
    public async Task FailedRefreshRestoresPriorTbsAndAllowsAnotherRefresh()
    {
        var loads = 0;
        using var session = CreateSession(loadTbs: _ => ++loads == 1
            ? Task.FromException<string>(new IOException("fixture"))
            : Task.FromResult("refreshed"));
        session.UpdateTbs("before");
        var before = session.CurrentState;

        await Assert.ThrowsExactlyAsync<IOException>(() => session.RefreshTbsAsync("refresh"));

        Assert.AreEqual(before, session.CurrentState);
        Assert.AreEqual("before", session.HttpCore.Account!.Tbs);
        Assert.AreEqual("refreshed", await session.RefreshTbsAsync("retry").WaitAsync(BarrierTimeout));
        Assert.AreEqual(before with { Tbs = "refreshed" }, session.CurrentState);
        Assert.AreEqual("refreshed", session.HttpCore.Account.Tbs);
    }

    [TestMethod]
    public async Task BlankTbsCannotReplaceSuccessfulRefreshOrCachedAccountValue()
    {
        using var session = CreateSession(loadTbs: _ => Task.FromResult(" "));
        session.UpdateTbs("before");
        var before = session.CurrentState;

        var error = await Assert.ThrowsExactlyAsync<TiebaConfigurationException>(() => session.RefreshTbsAsync("refresh"));
        Assert.Contains("Tbs", error.Message);
        Assert.AreEqual(before, session.CurrentState);
        Assert.ThrowsExactly<TiebaConfigurationException>(() => session.UpdateTbs(" "));

        Assert.AreEqual(before, session.CurrentState);
        Assert.AreEqual("before", await session.GetTbsAsync().WaitAsync(BarrierTimeout));
    }

    [TestMethod]
    public async Task CancelledZIdWaiterPreservesActiveInitializationAndAllowsAnother()
    {
        using var session = CreateSession();
        session.UpdateZId("before");
        var before = session.CurrentState;
        var loading = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = session.ExecuteZIdInitializationAsync("InitZIdAsync", _ => loading.Task);

        await CancelWaiterAsync(session, before with { ZIdState = Initializing }, first,
            token => session.ExecuteZIdInitializationAsync("waiter", _ => throw new AssertFailedException(), token),
            () => loading.SetResult("first"));

        var result = await first;
        Assert.AreEqual("first", result);
        session.UpdateZId(result);
        Assert.AreEqual(before with { ZId = "first" }, session.CurrentState);
        var next = await session.ExecuteZIdInitializationAsync("next", _ => Task.FromResult("next"))
            .WaitAsync(BarrierTimeout);
        Assert.AreEqual("next", next);
        session.UpdateZId(next);
        Assert.AreEqual(before with { ZId = "next" }, session.CurrentState);
    }

    [TestMethod]
    public async Task FailedZIdRestoresPriorState()
    {
        using var session = CreateSession();
        session.UpdateZId("before");
        var before = session.CurrentState;

        await Assert.ThrowsExactlyAsync<IOException>(() => session.ExecuteZIdInitializationAsync(
            "InitZIdAsync", _ => Task.FromException<string>(new IOException("fixture"))));

        Assert.AreEqual(before.ZIdState, session.CurrentState.ZIdState);
        Assert.AreEqual("before", session.CurrentState.ZId);
        Assert.AreEqual("before", session.HttpCore.Account!.ZId);
        var result = await session.ExecuteZIdInitializationAsync("retry", _ => Task.FromResult("after"))
            .WaitAsync(BarrierTimeout);
        session.UpdateZId(result);
        Assert.AreEqual(before with { ZId = "after" }, session.CurrentState);
    }

    [TestMethod]
    public async Task BlankZIdCannotReplaceSuccessfulInitialization()
    {
        using var session = CreateSession();
        session.UpdateZId("before");
        var before = session.CurrentState;

        var error = await Assert.ThrowsExactlyAsync<TiebaConfigurationException>(() =>
            session.ExecuteZIdInitializationAsync("initialize", _ => Task.FromResult(" ")));
        Assert.Contains("ZId", error.Message);
        Assert.AreEqual(before, session.CurrentState);
        Assert.ThrowsExactly<TiebaConfigurationException>(() => session.UpdateZId(" "));

        Assert.AreEqual(before, session.CurrentState);
        Assert.AreEqual("before", session.HttpCore.Account!.ZId);
    }

    [TestMethod]
    public async Task CancelledSyncWaiterPreservesBothIdentifiersAndAllowsAnotherSync()
    {
        using var session = CreateSession();
        session.UpdateClientIdentifiers("client", "sample");
        var before = session.CurrentState;
        var loading = new TaskCompletionSource<(string, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = session.ExecuteClientSyncAsync("SyncAsync", _ => loading.Task);

        await CancelWaiterAsync(session, before with { ClientState = Initializing }, first,
            token => session.ExecuteClientSyncAsync("waiter", _ => throw new AssertFailedException(), token),
            () => loading.SetResult(("first-client", "first-sample")));

        var result = await first;
        Assert.AreEqual(("first-client", "first-sample"), result);
        session.UpdateClientIdentifiers(result.ClientId, result.SampleId);
        Assert.AreEqual(before with { ClientId = "first-client", SampleId = "first-sample" }, session.CurrentState);
        var next = await session.ExecuteClientSyncAsync("next", _ => Task.FromResult(("next-client", "next-sample")))
            .WaitAsync(BarrierTimeout);
        Assert.AreEqual(("next-client", "next-sample"), next);
        session.UpdateClientIdentifiers(next.ClientId, next.SampleId);
        Assert.AreEqual(before with { ClientId = "next-client", SampleId = "next-sample" }, session.CurrentState);
    }

    [TestMethod]
    public async Task FailedSyncRestoresBothIdentifiersAndAllowsRetry()
    {
        using var session = CreateSession();
        session.UpdateClientIdentifiers("client", "sample");
        var before = session.CurrentState;

        await Assert.ThrowsExactlyAsync<IOException>(() => session.ExecuteClientSyncAsync("SyncAsync",
            _ => Task.FromException<(string, string)>(new IOException("fixture"))));

        Assert.AreEqual(before, session.CurrentState);
        Assert.AreEqual("client", session.HttpCore.Account!.ClientId);
        Assert.AreEqual("sample", session.HttpCore.Account.SampleId);
        var result = await session.ExecuteClientSyncAsync("retry", _ => Task.FromResult(("new-client", "new-sample")))
            .WaitAsync(BarrierTimeout);
        session.UpdateClientIdentifiers(result.ClientId, result.SampleId);
        Assert.AreEqual(before with { ClientId = "new-client", SampleId = "new-sample" }, session.CurrentState);
    }

    [TestMethod]
    [DataRow(" ", "new-sample", "ClientId")]
    [DataRow("new-client", " ", "SampleId")]
    public async Task IncompleteSyncCannotPublishEitherIdentifier(string clientId, string sampleId, string missing)
    {
        using var session = CreateSession();
        session.UpdateClientIdentifiers("client", "sample");
        var before = session.CurrentState;

        var error = await Assert.ThrowsExactlyAsync<TiebaConfigurationException>(() =>
            session.ExecuteClientSyncAsync("sync", _ => Task.FromResult((clientId, sampleId))));
        Assert.Contains(missing, error.Message);
        Assert.AreEqual(before, session.CurrentState);
        var updateError = Assert.ThrowsExactly<TiebaConfigurationException>(
            () => session.UpdateClientIdentifiers(clientId, sampleId));
        Assert.Contains(missing, updateError.Message);

        Assert.AreEqual(before, session.CurrentState);
        Assert.AreEqual("client", session.HttpCore.Account!.ClientId);
        Assert.AreEqual("sample", session.HttpCore.Account.SampleId);
    }

    [TestMethod]
    public async Task CancelledWarmupWaiterLeavesActiveConnectionAndAllowsAnotherWarmup()
    {
        var connecting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connects = 0;
        using var session = CreateSession(connect: _ => ++connects == 2 ? connecting.Task : Task.CompletedTask);
        await session.WarmUpWebSocketAsync("initial");
        var before = session.CurrentState;
        var first = session.WarmUpWebSocketAsync("first");

        await CancelWaiterAsync(session, before with { WebSocketState = Initializing }, first,
            token => session.WarmUpWebSocketAsync("waiter", token), connecting.SetResult);

        Assert.AreEqual(2, connects);
        Assert.AreEqual(before, session.CurrentState);
        await session.WarmUpWebSocketAsync("next").WaitAsync(BarrierTimeout);
        Assert.AreEqual(3, connects);
        Assert.AreEqual(Ready, session.CurrentState.WebSocketState);
    }

    [TestMethod]
    public async Task FailedWarmupRestoresReadyStateAndAllowsRetry()
    {
        var connects = 0;
        using var session = CreateSession(connect: _ => ++connects == 2
            ? Task.FromException(new IOException("fixture"))
            : Task.CompletedTask);
        await session.WarmUpWebSocketAsync("first");
        var before = session.CurrentState;

        await Assert.ThrowsExactlyAsync<IOException>(() => session.WarmUpWebSocketAsync("second").WaitAsync(BarrierTimeout));

        Assert.AreEqual(before, session.CurrentState);
        await session.WarmUpWebSocketAsync("retry").WaitAsync(BarrierTimeout);
        Assert.AreEqual(3, connects);
        Assert.AreEqual(Ready, session.CurrentState.WebSocketState);
    }

    private static TiebaClientSession CreateSession(Func<CancellationToken, Task<string>>? loadTbs = null,
        Func<CancellationToken, Task>? connect = null) =>
        new(new TiebaOptions { Bduss = new string('b', 192) }, new SessionStateNoOpHttpCore(),
            new SessionStateRecordingWsCore(connect), loadTbs);

    private static async Task CancelWaiterAsync(TiebaClientSession session, TiebaSessionState expected,
        Task first, Func<CancellationToken, Task> wait, Action release)
    {
        using var cancellation = new CancellationTokenSource();
        try
        {
            Assert.AreEqual(expected, session.CurrentState);
            var waiter = wait(cancellation.Token);
            Assert.IsFalse(waiter.IsCompleted);
            await cancellation.CancelAsync();
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => waiter.WaitAsync(BarrierTimeout));
            Assert.AreEqual(cancellation.Token, error.CancellationToken);
            Assert.IsTrue(waiter.IsCanceled);
            Assert.IsFalse(first.IsCompleted);
            Assert.AreEqual(expected, session.CurrentState);
            var account = session.HttpCore.Account!;
            Assert.AreEqual(expected.Tbs, account.Tbs);
            Assert.AreEqual(expected.ZId, account.ZId);
            Assert.AreEqual(expected.ClientId, account.ClientId);
            Assert.AreEqual(expected.SampleId, account.SampleId);
        }
        finally
        {
            release();
            await first.WaitAsync(BarrierTimeout);
        }
    }
}
