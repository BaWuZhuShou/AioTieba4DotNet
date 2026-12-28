#nullable enable
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using AioTieba4DotNet.Transport.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class WebSocketShutdownRoutingTests
{
    private const int BusinessCommand = 42;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    [TestMethod]
    [DataRow(TiebaTransportMode.Auto, false)]
    [DataRow(TiebaTransportMode.Auto, true)]
    [DataRow(TiebaTransportMode.WebSocketOnly, false)]
    [DataRow(TiebaTransportMode.WebSocketOnly, true)]
    public async Task ShutdownAfterSendDoesNotReplay(TiebaTransportMode mode, bool cancelClose)
    {
        var connection = new ControlledWebSocketConnection();
        using var fixture = new RoutingFixture(mode, connection);
        using var caller = new CancellationTokenSource();
        using var closer = new CancellationTokenSource();
        var result = fixture.ExecuteAsync(caller.Token);

        await connection.Sent.Task.WaitAsync(Deadline);
        Assert.AreEqual(1001, connection.LastCommand);
        var handshakeSends = connection.SendCount;
        Assert.AreEqual(1, handshakeSends);
        connection.Receive.SetResult(new TiebaWebSocketFrameCodec().Pack([], 1001, connection.LastRequestId, null));
        await connection.SecondSent.Task.WaitAsync(Deadline);
        Assert.AreEqual(BusinessCommand, connection.LastCommand);
        Assert.IsFalse(result.IsCompleted);

        await using var reader = fixture.Socket.ListenAsync(caller.Token).GetAsyncEnumerator();
        var push = reader.MoveNextAsync().AsTask();
        try
        {
            Assert.IsFalse(push.IsCompleted);
            var close = fixture.Socket.CloseAsync(closer.Token);
            Assert.AreEqual(WebSocketCloseStatus.NormalClosure, await connection.Closing.Task.WaitAsync(Deadline));
            if (cancelClose)
            {
                closer.Cancel();
                var canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => close.WaitAsync(Deadline));
                Assert.AreEqual(closer.Token, canceled.CancellationToken);
                Assert.IsTrue(close.IsCanceled);
            }
            else
            {
                connection.Close.SetResult();
                await close.WaitAsync(Deadline);
            }

            await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => result.WaitAsync(Deadline));
            Assert.IsFalse(await push.WaitAsync(Deadline));
            Assert.AreEqual(1, fixture.WebSocketCalls);
            Assert.AreEqual(1, connection.CreateCount);
            Assert.AreEqual(1, connection.ConnectCount);
            Assert.AreEqual(1, connection.SendCount - handshakeSends);
            Assert.AreEqual(0, fixture.Http.SendCount);
            Assert.AreEqual(1, connection.CloseCount);
            Assert.AreEqual(1, connection.DisposeCount);
        }
        finally
        {
            caller.Cancel();
            connection.Close.TrySetResult();
            await Task.WhenAll(result, push).WaitAsync(Deadline).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Auto, 1)]
    [DataRow(TiebaTransportMode.WebSocketOnly, 0)]
    public async Task UnavailableBeforeDispatchUsesConfiguredFallback(TiebaTransportMode mode, int expectedHttpCalls)
    {
        var failure = new WebSocketException(WebSocketError.NotAWebSocket);
        var connection = new ControlledWebSocketConnection { OnConnect = _ => Task.FromException(failure) };
        connection.Close.SetResult();
        using var fixture = new RoutingFixture(mode, connection);
        var result = fixture.ExecuteAsync(CancellationToken.None);

        if (mode == TiebaTransportMode.Auto)
            Assert.AreEqual("http", await result.WaitAsync(Deadline));
        else
        {
            var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() =>
                result.WaitAsync(Deadline));
            Assert.AreSame(failure, error.InnerException);
        }

        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(1, connection.ConnectCount);
        Assert.AreEqual(0, fixture.WebSocketCalls);
        Assert.AreEqual(0, connection.SendCount);
        Assert.AreEqual(expectedHttpCalls, fixture.Http.SendCount);
        Assert.AreEqual(1, connection.DisposeCount);
    }

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, 0)]
    public async Task AutoFallsBackOnLateConnectFailureOnlyWhileSessionIsActive(bool disposeBeforeFailure,
        int expectedPosts)
    {
        var connect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new ControlledWebSocketConnection { OnConnect = _ => connect.Task };
        connection.Close.SetResult();
        using var fixture = new RoutingFixture(TiebaTransportMode.Auto, connection, borrowHttpClient: true);
        using var borrowed = fixture.HttpClient;
        var result = fixture.ExecuteAsync(CancellationToken.None);
        await connection.Connecting.Task.WaitAsync(Deadline);
        if (disposeBeforeFailure) await Task.Run(fixture.Dispose).WaitAsync(Deadline);
        Assert.IsFalse(result.IsCompleted);

        var failure = new IOException("late connect failure");
        connect.SetException(failure);
        if (disposeBeforeFailure)
        {
            var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(() =>
                result.WaitAsync(Deadline));
            Assert.AreSame(failure, error.InnerException);
        }
        else
        {
            Assert.AreEqual("http", await result.WaitAsync(Deadline));
        }

        Assert.AreEqual(expectedPosts, fixture.Http.SendCount);
        Assert.AreEqual(0, fixture.WebSocketCalls);
        Assert.AreEqual(0, connection.SendCount);
        Assert.AreEqual(1, connection.CreateCount);
        Assert.AreEqual(1, connection.ConnectCount);
        Assert.AreEqual(disposeBeforeFailure ? 0 : 1, connection.CloseCount);
        Assert.AreEqual(1, connection.DisposeCount);
        fixture.Dispose();
        Assert.AreEqual(0, fixture.Http.DisposeCount);
        Assert.AreEqual("available", await borrowed.GetStringAsync("https://fixture.invalid/check").WaitAsync(Deadline));
        Assert.AreEqual(expectedPosts + 1, fixture.Http.SendCount);
    }

    private sealed class RoutingFixture : IDisposable
    {
        private readonly TiebaClientSession _session;
        internal ControlledHttpHandler Http { get; } = new((request, _) =>
        {
            var body = (request.Method.Method, request.RequestUri!.AbsolutePath) switch
            {
                ("POST", "/write") => "http",
                ("GET", "/check") => "available",
                _ => throw new AssertFailedException("Unexpected request.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        });
        internal HttpClient HttpClient => _session.HttpCore.HttpClient;
        internal WebsocketCore Socket { get; }
        internal int WebSocketCalls { get; private set; }

        internal RoutingFixture(TiebaTransportMode mode, ControlledWebSocketConnection connection,
            bool borrowHttpClient = false)
        {
            var options = new TiebaOptions { TransportMode = mode };
            Socket = new WebsocketCore(null, new(), new(), connection, TiebaWebSocketOptions.Default, connection);
            var http = new HttpCore(options, new HttpClient(Http), ownsHttpClient: !borrowHttpClient);
            _session = new TiebaClientSession(options, http, Socket);
        }

        internal Task<string> ExecuteAsync(CancellationToken caller)
        {
            var descriptor = new TiebaOperationDescriptor<string>("fixture", TiebaOperationCapabilities.WebSocketPreferred(),
                ExecuteHttpAsync: (session, token) => session.HttpCore.SendAsync(
                    () => new HttpRequestMessage(HttpMethod.Post, "https://fixture.invalid/write"),
                    cancellationToken: token),
                ExecuteWebSocketAsync: async (session, token) =>
                {
                    WebSocketCalls++;
                    await session.WsCore.SendAsync(BusinessCommand, [1], cancellationToken: token);
                    return "ws";
                });
            return new TiebaOperationDispatcher(_session).ExecuteAsync(descriptor, caller);
        }

        public void Dispose() => _session.Dispose();
    }
}
