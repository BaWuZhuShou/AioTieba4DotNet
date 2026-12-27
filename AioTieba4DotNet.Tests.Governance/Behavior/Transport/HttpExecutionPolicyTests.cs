#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class HttpExecutionPolicyTests
{
    private static readonly Uri Target = new("https://fixture.invalid/read");

    [TestMethod]
    public async Task PreCanceledCallDoesNotCreateOrSendARequest()
    {
        using var caller = new CancellationTokenSource();
        caller.Cancel();
        var handler = new ControlledHttpHandler((_, _) => throw new AssertFailedException());
        using var client = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            TiebaHttpExecutionPolicy.Default.SendAsync(client, _ => throw new AssertFailedException(),
                true, TiebaHttpRequestKind.WebGet, caller.Token));

        Assert.AreEqual(caller.Token, error.CancellationToken);
        Assert.AreEqual(0, handler.SendCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task OnlyFiniteTimeoutLinksTheRequestToken(bool finite)
    {
        using var caller = new CancellationTokenSource();
        var policy = new TiebaHttpExecutionPolicy(finite ? TimeSpan.FromMinutes(1) : Timeout.InfiniteTimeSpan, 0);
        using var client = new HttpClient(new ControlledHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted))));
        CancellationToken observed = default;
        using var response = await policy.SendAsync(client, token =>
        {
            observed = token;
            return Task.FromResult(new HttpRequestMessage(HttpMethod.Get, Target));
        }, false, TiebaHttpRequestKind.WebGet, caller.Token);

        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        Assert.IsTrue(observed.CanBeCanceled);
        Assert.AreEqual(finite, observed != caller.Token);
    }

    [TestMethod]
    public async Task FailedWriteIsNotRetried()
    {
        var failure = new IOException("write interrupted");
        var writes = new ControlledHttpHandler((_, _) => throw failure);
        using var client = new HttpClient(writes);
        using var core = new HttpCore(new TiebaHttpExecutionPolicy(TimeSpan.FromMinutes(1), 1), client);

        var error = await Assert.ThrowsExactlyAsync<TiebaTransportException>(() => core.SendWebFormAsync(Target, []));
        Assert.AreSame(failure, error.InnerException);
        Assert.AreEqual(1, writes.SendCount);
    }

    [TestMethod]
    public async Task RetriableReadStopsAtTheConfiguredLimit()
    {
        var reads = new ControlledHttpHandler((_, _) => throw new HttpRequestException("unavailable"));
        using var client = new HttpClient(reads);
        using var core = new HttpCore(new TiebaHttpExecutionPolicy(Timeout.InfiniteTimeSpan, 1), client);

        var error = await Assert.ThrowsExactlyAsync<TiebaTransportException>(() => core.SendWebGetAsync(Target, []));
        Assert.IsInstanceOfType<HttpRequestException>(error.InnerException);
        Assert.AreEqual(2, reads.SendCount);
    }

    [TestMethod]
    public async Task InvalidRequestCannotBeRetried()
    {
        var failure = new InvalidOperationException("invalid request");
        var reads = new ControlledHttpHandler((_, _) => throw failure);
        using var client = new HttpClient(reads);
        using var core = new HttpCore(new TiebaHttpExecutionPolicy(Timeout.InfiniteTimeSpan, 1), client);

        var error = await Assert.ThrowsExactlyAsync<TiebaTransportException>(() => core.SendWebGetAsync(Target, []));
        Assert.AreSame(failure, error.InnerException);
        Assert.AreEqual(1, reads.SendCount);
    }

    [TestMethod]
    public async Task CancellationUnrelatedToCallerOrTimeoutCanRetryARead()
    {
        var attempts = 0;
        var reads = new ControlledHttpHandler((_, _) => ++attempts == 1
            ? throw new OperationCanceledException()
            : Task.FromResult(new HttpResponseMessage { Content = new StringContent("read") }));
        using var client = new HttpClient(reads);
        using var core = new HttpCore(new TiebaHttpExecutionPolicy(Timeout.InfiniteTimeSpan, 1), client);

        Assert.AreEqual("read", await core.SendWebGetAsync(Target, []));
        Assert.AreEqual(2, reads.SendCount);
    }

    [TestMethod]
    public async Task RetryOwnsOneBudgetAndTwoRequests()
    {
        using var caller = new CancellationTokenSource();
        var timeoutFactories = 0;
        CancellationTokenSource? budget = null;
        var policy = new TiebaHttpExecutionPolicy(TimeSpan.FromSeconds(42), 1, (duration, token) =>
        {
            Assert.AreEqual(TimeSpan.FromSeconds(42), duration);
            Assert.AreEqual(caller.Token, token);
            timeoutFactories++;
            return budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        });
        var requests = new List<HttpRequestMessage>();
        var handler = new ControlledHttpHandler((request, _) =>
        {
            requests.Add(request);
            if (requests.Count == 1) throw new IOException("read interrupted");
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent("read") });
        });
        using var client = new HttpClient(handler);
        using var core = new HttpCore(policy, client);

        Assert.AreEqual("read", await core.SendWebGetAsync(Target, [], caller.Token));
        Assert.AreEqual(1, timeoutFactories);
        Assert.HasCount(2, requests);
        Assert.AreNotSame(requests[0], requests[1]);
        Assert.IsNotNull(budget);
        Assert.ThrowsExactly<ObjectDisposedException>(budget.Cancel);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task CallerCancellationWinsOverTimeout(bool callerFirst)
    {
        using var caller = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource();
        var canceledCall = SendUntilCanceledAsync(() =>
        {
            if (callerFirst) caller.Cancel();
            timeout.Cancel();
            if (!callerFirst) caller.Cancel();
        }, false, caller.Token, timeout.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(() => canceledCall);
        Assert.IsTrue(canceledCall.IsCanceled);
    }

    [TestMethod]
    public async Task CallerCancellationAloneInterruptsTheActiveRead()
    {
        using var caller = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            SendUntilCanceledAsync(caller.Cancel, false, caller.Token, CancellationToken.None));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task TimeoutAloneStopsRetriableRead(bool duringRetry)
    {
        using var timeout = new CancellationTokenSource();
        var timeoutOnly = SendUntilCanceledAsync(timeout.Cancel, duringRetry, CancellationToken.None, timeout.Token);
        var error = await Assert.ThrowsExactlyAsync<TiebaTimeoutException>(() => timeoutOnly);

        Assert.IsInstanceOfType<OperationCanceledException>(error.InnerException);
        Assert.AreEqual("HTTP WebGet request to 'https://fixture.invalid/read' timed out.", error.Message);
    }

    private static async Task SendUntilCanceledAsync(Action cancel, bool duringRetry, CancellationToken caller,
        CancellationToken timeout)
    {
        var barrierTimeout = TimeSpan.FromSeconds(10);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempt = 0;
        var handler = new ControlledHttpHandler(async (_, token) =>
        {
            if (duringRetry && ++attempt == 1) throw new IOException("retryable read");
            entered.TrySetResult();
            // 两个取消信号均发出后再观察请求令牌，避免先到者提前结束处理器。
            await release.Task.WaitAsync(barrierTimeout, CancellationToken.None);
            token.ThrowIfCancellationRequested();
            throw new AssertFailedException("Expected the request token to be canceled.");
        });
        using var client = new HttpClient(handler);
        CancellationTokenSource? budget = null;
        var policy = new TiebaHttpExecutionPolicy(TimeSpan.FromMinutes(1), 1, (_, token) =>
        {
            Assert.IsNull(budget, "A retry must not restart the timeout.");
            return budget = CancellationTokenSource.CreateLinkedTokenSource(token, timeout);
        });
        using var core = new HttpCore(policy, client);

        var pending = core.SendWebGetAsync(Target, [], caller);
        await entered.Task.WaitAsync(barrierTimeout, CancellationToken.None);
        cancel();
        release.SetResult();
        try
        {
            await pending.WaitAsync(barrierTimeout, CancellationToken.None);
        }
        finally
        {
            Assert.AreEqual(duringRetry ? 2 : 1, handler.SendCount);
            Assert.IsNotNull(budget);
            Assert.ThrowsExactly<ObjectDisposedException>(budget.Cancel);
        }
    }
}
