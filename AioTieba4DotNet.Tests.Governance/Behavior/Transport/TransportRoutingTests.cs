#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using AioTieba4DotNet.Transport.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class TransportRoutingTests
{
    private static readonly string[] ConnectFallbackPath = ["ws.connect", "http.execute"];
    private static readonly string[] ExecutionFallbackPath = ["ws.connect", "ws.execute", "http.execute"];
    private static readonly string[] WebSocketPath = ["ws.connect", "ws.execute"];
    private static readonly string[] HttpPath = ["http.execute"];

    [TestMethod]
    public async Task AutomaticFallbackIsObserved()
    {
        CollectionAssert.AreEqual(ConnectFallbackPath,
            await RetainedTransportParitySupport.CaptureFallbackPathAsync("get_last_replyers"));
    }

    [TestMethod]
    public async Task UnavailableWebSocketFallsBackOnceInAutoMode()
    {
        var events = new List<string>();
        var result = await DispatchAsync(events, TiebaTransportMode.Auto, TiebaOperationCapabilities.WebSocketPreferred(),
            _ => throw new TiebaWebSocketUnavailableException("not connected"));

        Assert.AreEqual("http", result);
        CollectionAssert.AreEqual(ExecutionFallbackPath, events);
    }

    [TestMethod]
    public async Task WebSocketOnlyModePropagatesFailureWithoutHttp()
    {
        var events = new List<string>();
        var failure = new WebSocketException(WebSocketError.NotAWebSocket);
        var error = await Assert.ThrowsExactlyAsync<WebSocketException>(() => DispatchAsync(events,
            TiebaTransportMode.WebSocketOnly, TiebaOperationCapabilities.WebSocketPreferred(), _ => throw failure));

        Assert.AreSame(failure, error);
        CollectionAssert.AreEqual(WebSocketPath, events);
    }

    [TestMethod]
    public async Task HttpModeOnlyOverridesDualPathOperations()
    {
        var events = new List<string>();
        Assert.AreEqual("http", await DispatchAsync(events, TiebaTransportMode.Http,
            TiebaOperationCapabilities.WebSocketPreferred(), _ => "ws"));
        CollectionAssert.AreEqual(HttpPath, events);

        events.Clear();
        Assert.AreEqual("ws", await DispatchAsync(events, TiebaTransportMode.Http,
            TiebaOperationCapabilities.WebSocketOnly(), _ => "ws"));
        CollectionAssert.AreEqual(WebSocketPath, events);
    }

    [TestMethod]
    public async Task LostConnectionAfterSendAndBusinessErrorsAreNeverReplayed()
    {
        await AssertNoFallbackAsync(new TiebaWebSocketConnectionLostException("connection lost after send"));
        await AssertNoFallbackAsync(new TieBaServerException(42, "business error"));
        await AssertNoFallbackAsync(new OperationCanceledException());
    }

    [TestMethod]
    public async Task CallerCancellationPreventsFallbackEvenForAnUnavailableSocket()
    {
        using var caller = new CancellationTokenSource();
        var events = new List<string>();
        var failure = new TiebaWebSocketUnavailableException("unavailable while canceling");
        var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() =>
            DispatchAsync(events, TiebaTransportMode.Auto, TiebaOperationCapabilities.WebSocketPreferred(), token =>
            {
                Assert.AreEqual(caller.Token, token);
                caller.Cancel();
                throw failure;
            }, cancellationToken: caller.Token));

        Assert.AreSame(failure, error);
        CollectionAssert.AreEqual(WebSocketPath, events);
    }

    [TestMethod]
    public async Task UnsupportedPathDoesNotExecute()
    {
        await AssertUnsupportedAsync(new TiebaOperationCapabilities((TiebaOperationTransportKind)(-1)),
            true, true, "The transport kind is not recognized.");
        await AssertUnsupportedAsync(TiebaOperationCapabilities.HttpOnly(),
            false, true, "No HTTP execution path exists.");
        await AssertUnsupportedAsync(TiebaOperationCapabilities.WebSocketOnly(),
            true, false, "No WebSocket execution path exists.");

        static async Task AssertUnsupportedAsync(TiebaOperationCapabilities capabilities, bool hasHttpPath,
            bool hasWebSocketPath, string reason)
        {
            var events = new List<string>();
            var error = await Assert.ThrowsExactlyAsync<TiebaUnsupportedOperationException>(() => DispatchAsync(
                events, TiebaTransportMode.Auto, capabilities, hasWebSocketPath ? _ => "ws" : null,
                hasHttpPath: hasHttpPath));

            Assert.AreEqual($"Operation 'fixture' has no valid transport path. {reason}", error.Message);
            Assert.IsNull(error.InnerException);
            Assert.IsEmpty(events);
        }
    }

    [TestMethod]
    public async Task UnavailableSocketWithNoHttpFallbackRetainsTheOriginalFailure()
    {
        var events = new List<string>();
        var failure = new TiebaWebSocketUnavailableException("before send");
        var error = await Assert.ThrowsExactlyAsync<TiebaUnsupportedOperationException>(() => DispatchAsync(events,
            TiebaTransportMode.Auto, TiebaOperationCapabilities.WebSocketPreferred(), _ => throw failure,
            hasHttpPath: false));

        Assert.AreSame(failure, error.InnerException);
        Assert.AreEqual("Operation 'fixture' has no valid transport path. " +
            "The WebSocket path is unavailable and no HTTP fallback path exists.", error.Message);
        CollectionAssert.AreEqual(WebSocketPath, events);
    }

    [TestMethod]
    public void RequireAuthenticatedAccountReturnsTheSessionsAccount()
    {
        var options = new TiebaOptions { Bduss = new string('b', 192) };
        using var client = new HttpClient(new ControlledHttpHandler((_, _) => throw new AssertFailedException()));
        using var session = new TiebaClientSession(options, client);

        var account = new TiebaOperationDispatcher(session).RequireAuthenticatedAccount("fixture");
        Assert.AreSame(session.HttpCore.Account, account);
        Assert.AreEqual(options.Bduss, account.Bduss);
    }

    private static async Task AssertNoFallbackAsync<T>(T failure) where T : Exception
    {
        var events = new List<string>();
        var error = await Assert.ThrowsExactlyAsync<T>(() => DispatchAsync(events,
            TiebaTransportMode.Auto, TiebaOperationCapabilities.WebSocketPreferred(), _ => throw failure));

        Assert.AreSame(failure, error);
        CollectionAssert.AreEqual(WebSocketPath, events);
    }

    private static async Task<string> DispatchAsync(List<string> events, TiebaTransportMode mode,
        TiebaOperationCapabilities capabilities, Func<CancellationToken, string>? executeWebSocket,
        bool hasHttpPath = true, CancellationToken cancellationToken = default)
    {
        using var http = new HttpClient(new ControlledHttpHandler((_, _) => throw new AssertFailedException()));
        var socket = new TransportParityRecordingWsCore(_ =>
        {
            events.Add("ws.connect");
            return Task.CompletedTask;
        });
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = mode }, new HttpCore(http), socket);
        var descriptor = new TiebaOperationDescriptor<string>("fixture", capabilities,
            ExecuteHttpAsync: hasHttpPath ? (_, _) =>
            {
                events.Add("http.execute");
                return Task.FromResult("http");
            } : null,
            ExecuteWebSocketAsync: executeWebSocket is null ? null : (_, token) =>
            {
                events.Add("ws.execute");
                return Task.FromResult(executeWebSocket(token));
            });

        return await new TiebaOperationDispatcher(session).ExecuteAsync(descriptor, cancellationToken);
    }
}
