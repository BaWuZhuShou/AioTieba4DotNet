#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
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
    [DataRow(false)]
    [DataRow(true)]
    public async Task PreCanceledCallDoesNotCreateOrSendARequest(bool useDefaults)
    {
        using var caller = new CancellationTokenSource();
        caller.Cancel();
        var requests = 0;
        var handler = new ControlledHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)));
        using var client = new HttpClient(handler);
        var policy = useDefaults
            ? TiebaHttpExecutionPolicy.Default
            : new TiebaHttpExecutionPolicy(Timeout.InfiniteTimeSpan, 1);
        Task<HttpResponseMessage> ReadAsync(CancellationToken token) => policy.SendAsync(client, _ =>
        {
            requests++;
            return Task.FromResult(new HttpRequestMessage(HttpMethod.Get, Target));
        }, true, TiebaHttpRequestKind.WebGet, token);

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => ReadAsync(caller.Token));
        Assert.AreEqual(caller.Token, error.CancellationToken);
        Assert.AreEqual(0, requests);
        Assert.AreEqual(0, handler.SendCount);

        using var next = await ReadAsync(CancellationToken.None);
        Assert.AreEqual(HttpStatusCode.Accepted, next.StatusCode);
        Assert.AreEqual(1, requests);
        Assert.AreEqual(1, handler.SendCount);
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
    public async Task InvalidOperationIsNeverRetried()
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
    public async Task FactoryFailureUsesOnlyTheCurrentCallsLastRequestUri()
    {
        var attempts = 0;
        var failure = new InvalidOperationException("request construction failed");
        var handler = new ControlledHttpHandler((_, _) => throw new IOException("retry this read"));
        using var client = new HttpClient(handler);
        using var core = new HttpCore(new TiebaHttpExecutionPolicy(Timeout.InfiniteTimeSpan, 2), client);

        var retryError = await Assert.ThrowsExactlyAsync<TiebaTransportException>(() => core.SendAsync(() =>
        {
            attempts++;
            if (attempts == 1) return new HttpRequestMessage(HttpMethod.Get, Target);
            throw failure;
        }, allowRetry: true));

        Assert.AreSame(failure, retryError.InnerException);
        Assert.AreEqual("HTTP Custom request to 'https://fixture.invalid/read' failed.", retryError.Message);
        Assert.AreEqual(2, attempts);

        var nextError = await Assert.ThrowsExactlyAsync<TiebaTransportException>(() => core.SendAsync(() =>
        {
            attempts++;
            throw failure;
        }, allowRetry: true));
        Assert.AreSame(failure, nextError.InnerException);
        Assert.AreEqual("HTTP Custom request to '<unknown-uri>' failed.", nextError.Message);
        Assert.AreEqual(3, attempts);
        Assert.AreEqual(1, handler.SendCount);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public async Task EmptyAttemptRangeDoesNotConstructOrSendRequests(int retries)
    {
        var timeoutSources = 0;
        var requests = 0;
        var policy = new TiebaHttpExecutionPolicy(Timeout.InfiniteTimeSpan, retries, (_, _) =>
        {
            timeoutSources++;
            return null;
        });
        var handler = new ControlledHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage()));
        using var client = new HttpClient(handler);

        Task<HttpResponseMessage> SendAsync() => policy.SendAsync(client, _ =>
        {
            requests++;
            return Task.FromResult(new HttpRequestMessage(HttpMethod.Get, Target));
        }, true, TiebaHttpRequestKind.WebGet);

#if !DEBUG
        if (retries == int.MaxValue)
        {
            await Assert.ThrowsExactlyAsync<OverflowException>(SendAsync);
            Assert.AreEqual(0, timeoutSources);
        }
        else
#endif
        {
            var error = await Assert.ThrowsExactlyAsync<TiebaTransportException>(SendAsync);
            Assert.AreEqual("HTTP WebGet request to '<unknown-uri>' failed.", error.Message);
            Assert.IsNull(error.InnerException);
            Assert.AreEqual(1, timeoutSources);
        }

        Assert.AreEqual(0, requests);
        Assert.AreEqual(0, handler.SendCount);
    }

    [TestMethod]
    public void PublicClientRejectsNegativeReadRetries()
    {
        var error = Assert.ThrowsExactly<TiebaConfigurationException>(() =>
        {
            using var client = new TiebaClient(new TiebaOptions { MaxReadRetryAttempts = -1 });
        });
        Assert.AreEqual("MaxReadRetryAttempts must be greater than or equal to 0.", error.Message);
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
