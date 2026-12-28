#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Chatrooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class ChatroomConnectionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task TokenFailureStopsBeforeHandshake()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var peer = new LoopbackChatroomPeer();
        using var response = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("invalid") };
        using var tokenHandler = new ControlledHttpHandler((_, _) => Task.FromResult(response));
        var sender = peer.CreateSender(tokenHandler);
        var closed = peer.ExpectCloseAsync(deadline.Token);

        var error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
            sender.SendMessageAsync(CreateRequest(), deadline.Token));
        await closed;

        Assert.AreEqual(HttpStatusCode.Forbidden, error.StatusCode);
        Assert.AreEqual(1, tokenHandler.SendCount);
        Assert.AreEqual(0, peer.BusinessFrames);
        Assert.AreEqual(1, tokenHandler.DisposeCount);
        Assert.IsTrue(peer.ClientHandle.IsClosed);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task TlsFailureDoesNotFetchToken()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var peer = new LoopbackChatroomPeer();
        using var tokenHandler = new ControlledHttpHandler((_, _) => throw new AssertFailedException());
        var sender = peer.CreateSender(tokenHandler, trustCertificate: false);
        var closed = peer.ExpectCloseAsync(deadline.Token, expectTlsFailure: true);

        await Assert.ThrowsExactlyAsync<AuthenticationException>(() =>
            sender.SendMessageAsync(CreateRequest(), deadline.Token));
        await closed;

        Assert.AreEqual(0, peer.TokenClients);
        Assert.AreEqual(0, tokenHandler.SendCount);
        Assert.AreEqual(0, peer.BusinessFrames);
        Assert.IsTrue(peer.ClientHandle.IsClosed);
    }

    [TestMethod]
    public async Task PreCanceledConnectReleasesSocketBeforeFetchingToken()
    {
        using var peer = new LoopbackChatroomPeer();
        using var tokenHandler = new ControlledHttpHandler((_, _) => throw new AssertFailedException());
        var sender = peer.CreateSender(tokenHandler);
        var token = new CancellationToken(canceled: true);

        var send = sender.SendMessageAsync(CreateRequest(), token);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => send.WaitAsync(Timeout));

        Assert.AreEqual(token, error.CancellationToken);
        Assert.IsTrue(send.IsCanceled);
        Assert.AreEqual(0, peer.TokenClients);
        Assert.AreEqual(0, tokenHandler.SendCount);
        Assert.IsTrue(peer.ClientHandle.IsClosed);
    }

    [TestMethod]
    public void DefaultsRequireSystemTrustAndAllocateIndependentClients()
    {
        var options = ChatroomConnectionOptions.Default;
        Assert.AreEqual("common.lcs.baidu.com", options.Host);
        Assert.AreEqual(443, options.Port);
        var tls = options.CreateTlsOptions();
        Assert.AreEqual(options.Host, tls.TargetHost);
        Assert.AreEqual(SslProtocols.Tls12 | SslProtocols.Tls13, tls.EnabledSslProtocols);
        Assert.AreEqual(X509RevocationMode.Online, tls.CertificateRevocationCheckMode);
        Assert.IsNull(tls.RemoteCertificateValidationCallback);
        Assert.IsNull(tls.CertificateChainPolicy);

        using var tcp = options.CreateTcpClient();
        using var secondTcp = options.CreateTcpClient();
        Assert.AreNotSame(tcp, secondTcp);
        Assert.AreEqual(AddressFamily.InterNetwork, tcp.Client.AddressFamily);
        using var first = options.CreateTokenClient();
        using var second = options.CreateTokenClient();
        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    [DataRow("{\"token\":\"fixture-token\"}", "fixture-token")]
    [DataRow("{\"token\":\"\"}", "")]
    [DataRow("{\"token\":null}", "")]
    [DataRow("{}", "")]
    public async Task TokenReplyFeedsHandshakeAndClientsAreReleased(string body, string expectedToken)
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var peer = new LoopbackChatroomPeer();
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        HttpContent? requestBody = null;
        using var tokenHandler = new ControlledHttpHandler(async (request, token) =>
        {
            requestBody = request.Content;
            await AssertTokenRequestAsync(request, token);
            return response;
        });
        var sender = peer.CreateSender(tokenHandler);
        var replies = peer.ReplyAsync(() => Assert.AreEqual(1, tokenHandler.DisposeCount), deadline.Token);

        var sent = sender.SendMessageAsync(CreateRequest(), deadline.Token);
        await Task.WhenAll(replies, sent);

        Assert.IsTrue(await sent);
        Assert.AreEqual(1, peer.TokenClients);
        Assert.AreEqual(1, tokenHandler.SendCount);
        Assert.AreEqual(1, tokenHandler.DisposeCount);
        Assert.IsNotNull(requestBody);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => requestBody.ReadAsStringAsync());
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => response.Content.ReadAsStringAsync());
        Assert.IsTrue(peer.ClientHandle.IsClosed);
        Assert.AreEqual(4, peer.BusinessFrames);
        CollectionAssert.AreEqual(new[] { (1L, 1L), (4L, 1L), (2L, 50L), (3L, 185L) },
            peer.Requests.Select(frame => (frame.Meta.Request.ServiceId, frame.Meta.Request.MethodId)).ToArray());
        var handshake = RpcData.Parser.ParseFrom(peer.Requests[0].Body).LcmRequest;
        Assert.AreEqual(expectedToken, handshake.Token);
        Assert.AreEqual("fixture-device", handshake.Common.Cuid);
        Assert.AreEqual("3460016", handshake.Common.SdkVersion);
        Assert.AreEqual("12.68.1.0", handshake.Common.AppVersion);
        Assert.AreEqual("wifi", handshake.Common.Network);
    }

    [TestMethod]
    public async Task InvalidTokenJsonIsReportedWithoutHandshake()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var peer = new LoopbackChatroomPeer();
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("invalid") };
        using var tokenHandler = new ControlledHttpHandler((_, _) => Task.FromResult(response));
        var sender = peer.CreateSender(tokenHandler);
        var closed = peer.ExpectCloseAsync(deadline.Token);

        await Assert.ThrowsExactlyAsync<JsonReaderException>(() =>
            sender.SendMessageAsync(CreateRequest(), deadline.Token));
        await closed;

        Assert.AreEqual(1, tokenHandler.SendCount);
        Assert.AreEqual(0, peer.BusinessFrames);
        Assert.AreEqual(1, tokenHandler.DisposeCount);
        Assert.IsTrue(peer.ClientHandle.IsClosed);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task TokenTransportFailurePropagatesOnceAndClosesConnection()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var peer = new LoopbackChatroomPeer();
        var failure = new HttpRequestException("fixture failure");
        using var tokenHandler = new ControlledHttpHandler((_, _) => Task.FromException<HttpResponseMessage>(failure));
        var sender = peer.CreateSender(tokenHandler);
        var closed = peer.ExpectCloseAsync(deadline.Token);

        var error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
            sender.SendMessageAsync(CreateRequest(), deadline.Token));
        await closed;

        Assert.AreSame(failure, error);
        Assert.AreEqual(1, tokenHandler.SendCount);
        Assert.AreEqual(0, peer.BusinessFrames);
        Assert.AreEqual(1, tokenHandler.DisposeCount);
        Assert.IsTrue(peer.ClientHandle.IsClosed);
    }

    [TestMethod]
    public async Task CancellationDuringTokenFetchPreservesCallerAndClosesConnection()
    {
        using var deadline = new CancellationTokenSource(Timeout);
        using var caller = new CancellationTokenSource();
        using var peer = new LoopbackChatroomPeer();
        using var tokenHandler = new ControlledHttpHandler((_, token) =>
        {
            caller.Cancel();
            token.ThrowIfCancellationRequested();
            throw new AssertFailedException("请求没有收到调用方取消信号。");
        });
        var sender = peer.CreateSender(tokenHandler);
        var closed = peer.ExpectCloseAsync(deadline.Token);

        var send = sender.SendMessageAsync(CreateRequest(), caller.Token);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => send.WaitAsync(deadline.Token));
        await closed;

        Assert.AreEqual(caller.Token, error.CancellationToken);
        Assert.IsTrue(send.IsCanceled);
        Assert.AreEqual(1, tokenHandler.SendCount);
        Assert.AreEqual(0, peer.BusinessFrames);
        Assert.AreEqual(1, tokenHandler.DisposeCount);
        Assert.IsTrue(peer.ClientHandle.IsClosed);
    }

    private static async Task AssertTokenRequestAsync(HttpRequestMessage request, CancellationToken token)
    {
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.AreEqual(new Uri("https://pim.baidu.com/rest/5.0/generate_lcm_token"), request.RequestUri);
        Assert.AreEqual("pim.baidu.com", request.Headers.Host);
        Assert.AreEqual("okhttp/3.11.0", request.Headers.UserAgent.ToString());
        Assert.AreEqual("gzip", request.Headers.AcceptEncoding.ToString());
        Assert.IsNotNull(request.Content);
        Assert.AreEqual("application/json; charset=utf-8", request.Content.Headers.ContentType!.ToString());
        var payload = JObject.Parse(await request.Content.ReadAsStringAsync(token));
        var timestamp = payload.Value<long>("ts");
        Assert.IsGreaterThan(0L, timestamp);
        var expected = JObject.Parse("""
            {
              "app_id":"10773430","app_version":"12.68.1.0","cuid":"fixture-device","device_type":"android",
              "manufacture":"","model_type":"","sdk_version":"3460016","user_key":""
            }
            """);
        expected["ts"] = timestamp;
        expected["request_id"] = timestamp.ToString(CultureInfo.InvariantCulture);
        expected["sign"] = ComputeExpectedTokenSignature(timestamp);
        Assert.IsTrue(JToken.DeepEquals(expected, payload));
    }

    [SuppressMessage("Security Hotspot", "S4790:Using weak hashing algorithms is security-sensitive",
        Justification = "The offline fixture independently computes the MD5 signature required by the chatroom token protocol.")]
    private static string ComputeExpectedTokenSignature(long timestamp)
    {
        var input = Encoding.UTF8.GetBytes($"10773430fixture-deviceandroid{timestamp}");
        return Convert.ToHexStringLower(CryptographicOperations.HashData(HashAlgorithmName.MD5, input));
    }

    private static ChatroomSendRequest CreateRequest() => new(
        new SessionAccount(new string('x', 192))
        {
            SampleId = "fixture-sample", CuidGalaxy2 = "fixture-device", C3Aid = "fixture-c3"
        }, new UserInfo { UserId = 31, UserName = "普通", Portrait = "head" },
        new ForumLevelInfo { UserLevel = 5 }, 37, 42, "离线消息", null, -1);
}
