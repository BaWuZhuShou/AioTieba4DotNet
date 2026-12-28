#nullable enable
using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Client;

[TestClass]
public sealed class ClientBoundaryTests
{
    private static readonly string[] LifecycleMethods = ["InitWebSocketAsync", "InitZIdAsync", "SyncAsync"];

    [TestMethod]
    public void NullAccountAndMissingOptionsHaveDistinctConstructionErrors()
    {
        var missingAccount = Assert.ThrowsExactly<ArgumentNullException>(
            () => new TiebaClient((AioTieba4DotNet.Contracts.Account)null!));
        Assert.AreEqual("account", missingAccount.ParamName);

        var missingOptions = Assert.ThrowsExactly<TiebaConfigurationException>(
            () => new TiebaClient((TiebaOptions)null!));
        Assert.Contains("TiebaOptions", missingOptions.Message);
    }

    [TestMethod]
    public void LifecycleHasNoMessageMethods()
    {
        CollectionAssert.AreEquivalent(LifecycleMethods,
            typeof(IClientProtocol).GetMethods().Select(x => x.Name).ToArray());
    }

    [TestMethod]
    public async Task PreCancellationWinsOverMissingCredentials()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var token = new CancellationToken(canceled: true);

        Task[] tasks = [client.Client.InitWebSocketAsync(token), client.Client.InitZIdAsync(token), client.Client.SyncAsync(token)];
        foreach (var task in tasks)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task);
            Assert.AreEqual(token, error.CancellationToken);
            Assert.IsTrue(task.IsCanceled);
        }

        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => client.Client.InitWebSocketAsync());
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => client.Client.InitZIdAsync());
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => client.Client.SyncAsync());
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task WebSocketWarmupConnectsWithoutSendingMessages()
    {
        using var transport = new ForumLookupTestTransport();
        var options = new TiebaOptions { Bduss = new string('b', 192) };
        var connects = 0;
        var ws = new SessionStateRecordingWsCore(_ =>
        {
            connects++;
            return Task.CompletedTask;
        });
        using var session = new TiebaClientSession(options, new HttpCore(options, transport.CreateClient("client")), ws);
        var protocol = new ClientProtocol(new TiebaOperationDispatcher(session));

        await protocol.InitWebSocketAsync();

        Assert.AreEqual(1, connects);
        Assert.AreEqual(TiebaSessionResourceState.Ready, session.CurrentState.WebSocketState);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task SyncPublishesIdentifiersTogetherAndPreservesThemAfterFailure()
    {
        const string path = "/c/s/sync";
        using var transport = new ForumLookupTestTransport();
        var options = new TiebaOptions { Bduss = new string('b', 192) };
        using var session = new TiebaClientSession(options, transport.CreateClient("client"));
        var protocol = new ClientProtocol(new TiebaOperationDispatcher(session));
        transport.ExpectJson(path, """{"error_code":0,"client":{"client_id":"client-a"},"wl_config":{"sample_id":"sample-a"}}""");
        transport.ExpectJson(path, """{"error_code":0,"client":{"client_id":"client-b"},"wl_config":{"sample_id":""}}""");

        var result = await protocol.SyncAsync();
        Assert.AreEqual(("client-a", "sample-a"), result);
        await Assert.ThrowsExactlyAsync<TiebaConfigurationException>(() => protocol.SyncAsync());

        Assert.AreEqual(TiebaSessionResourceState.Ready, session.CurrentState.ClientState);
        Assert.AreEqual("client-a", session.CurrentState.ClientId);
        Assert.AreEqual("sample-a", session.CurrentState.SampleId);
        transport.AssertComplete(path, path);
    }

    [TestMethod]
    public async Task ZIdInitializationPublishesTokenToSessionAndAccount()
    {
        var options = new TiebaOptions { Bduss = new string('b', 192) };
        var ws = new SessionStateRecordingWsCore();
        using var handler = new TransportParityCapturingHttpMessageHandler(request =>
        {
            // 仅回显当前合成会话的请求参数，响应末尾保留协议的 16 字节尾段。
            var skey = HttpUtility.ParseQueryString(request.RequestUri!.Query)["skey"];
            var cipher = ws.Account!.AesCbcCipher!;
            var token = cipher.EncryptCbc("""{"token":"fixture-zid"}"""u8, cipher.IV);
            var data = Convert.ToBase64String([.. token, .. new byte[16]]);
            return ForumLookupTestTransport.JsonResponse(JsonConvert.SerializeObject(new { skey, data }));
        });
        using var http = new HttpClient(handler);
        using var session = new TiebaClientSession(options, new HttpCore(options, http), ws);
        var protocol = new ClientProtocol(new TiebaOperationDispatcher(session));

        var result = await protocol.InitZIdAsync();

        Assert.AreEqual("fixture-zid", result);
        Assert.AreEqual(result, session.CurrentState.ZId);
        Assert.AreEqual(result, ws.Account!.ZId);
        Assert.AreEqual(TiebaSessionResourceState.Ready, session.CurrentState.ZIdState);
    }
}
