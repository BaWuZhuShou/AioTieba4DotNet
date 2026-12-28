#nullable enable
using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using AioTieba4DotNet.Api.AddPost;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

[TestClass]
public sealed class PostSubmissionTests
{
    private const string PostPath = "/c/c/post/add";
    private const string Content = "合成回复 + &\n第二行";
    private static readonly string Stoken = new('s', 64);

    [TestMethod]
    [DataRow(TiebaTransportMode.Http, null)]
    [DataRow(TiebaTransportMode.Http, "回复者")]
    [DataRow(TiebaTransportMode.Auto, null)]
    [DataRow(TiebaTransportMode.WebSocketOnly, "回复者")]
    public Task AddPostPreservesBodyAndOptionalName(TiebaTransportMode mode, string? name) =>
        AssertSubmissionAsync(mode, name, Reply("0"), async result => Assert.IsTrue(await result));

    [TestMethod]
    [DataRow(TiebaTransportMode.Http, false)]
    [DataRow(TiebaTransportMode.Http, true)]
    [DataRow(TiebaTransportMode.Auto, false)]
    [DataRow(TiebaTransportMode.Auto, true)]
    public Task AddPostAcceptsSuccessWithoutDataOrInfo(TiebaTransportMode mode, bool hasData)
    {
        var response = new AddPostResIdl { Error = new Error() };
        if (hasData)
            response.Data = new AddPostResIdl.Types.DataRes();
        return AssertSubmissionAsync(mode, "", response, async result => Assert.IsTrue(await result));
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.Auto)]
    [DataRow(TiebaTransportMode.WebSocketOnly)]
    public Task AddPostRequiresVerificationWithoutReplay(TiebaTransportMode mode) =>
        AssertSubmissionAsync(mode, null, Reply("1"), async result =>
        {
            var error = await Assert.ThrowsExactlyAsync<TiebaException>(() => result);
            Assert.AreEqual("Need verify code", error.Message);
        });

    [TestMethod]
    [DataRow(TiebaTransportMode.Http, "0")]
    [DataRow(TiebaTransportMode.Auto, "0")]
    [DataRow(TiebaTransportMode.Http, "1")]
    [DataRow(TiebaTransportMode.Auto, "1")]
    [DataRow(TiebaTransportMode.WebSocketOnly, "1")]
    public Task AddPostReportsServerRejectionBeforeVerificationWithoutReplay(TiebaTransportMode mode, string needVcode)
    {
        var response = Reply(needVcode);
        response.Error = new Error { Errorno = 403, Errmsg = "拒绝回复" };
        return AssertSubmissionAsync(mode, "回复者", response, async result =>
        {
            var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => result);
            Assert.AreEqual(403, error.Code);
            Assert.Contains("拒绝回复", error.Message);
        });
    }

    [TestMethod]
    public async Task AutoFallsBackOnceWhenWarmupFailsBeforeSending()
    {
        var attempts = 0;
        var ws = new TransportParityRecordingWsCore(_ =>
        {
            attempts++;
            throw new TiebaWebSocketUnavailableException("offline");
        });
        using var transport = new ForumLookupTestTransport();
        using var session = CreateSession(transport, TiebaTransportMode.Auto, ws);
        ExpectPost(transport, Reply("0"), "回复者");

        Assert.IsTrue(await CreateModule(session).AddPostAsync(ForumName, ThreadId, Content, "回复者"));

        Assert.AreEqual(1, attempts);
        transport.AssertComplete(LoginPath, FidPath, PostPath);
    }

    [TestMethod]
    public async Task RawPostUsesEmptyStringsForUnsetSessionFields()
    {
        var http = new RecordingHttpCore(Reply("0").ToByteArray());
        http.SetAccount(new SessionAccount(ValidBduss));
        var ws = new RecordingWsCore(() => throw new AssertFailedException("Unexpected WebSocket request."));

        Assert.IsTrue(await new AddPost(http, ws).RequestHttpAsync(ForumName, ForumId, ThreadId, Content));

        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual(0, ws.SendCount);
        var common = AddPostReqIdl.Parser.ParseFrom(http.LastAppProtoData).Data.Common;
        Assert.AreEqual(ValidBduss, common.BDUSS);
        Assert.AreEqual("", common.ClientId);
        Assert.AreEqual("", common.SampleId);
        Assert.AreEqual("", common.Tbs);
        Assert.AreEqual("", common.ZId);
        Assert.AreEqual("", common.Stoken);
    }

    private static AddPostResIdl Reply(string needVcode) => new()
    {
        Error = new Error(),
        Data = new AddPostResIdl.Types.DataRes
        {
            Info = new AddPostResIdl.Types.DataRes.Types.PostAntiInfo { NeedVcode = needVcode }
        }
    };

    private static async Task AssertSubmissionAsync(TiebaTransportMode mode, string? name, AddPostResIdl response,
        Func<Task<bool>, Task> assertResult)
    {
        using var transport = new ForumLookupTestTransport();
        var ws = new RecordingWsCore(() => CreateWsResponse(response.ToByteArray()));
        using var session = CreateSession(transport, mode, ws);
        if (mode == TiebaTransportMode.Http)
            ExpectPost(transport, response, name);

        await assertResult(CreateModule(session).AddPostAsync(ForumName, ThreadId, Content, name));

        if (mode == TiebaTransportMode.Http)
        {
            Assert.AreEqual(0, ws.ConnectCount);
            Assert.AreEqual(0, ws.SendCount);
            transport.AssertComplete(LoginPath, FidPath, PostPath);
            return;
        }

        transport.AssertComplete(LoginPath, FidPath);
        Assert.AreEqual(1, ws.ConnectCount);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(309731, ws.LastCommand);
        AssertPost(ws.LastWsData, name);
    }

    private static TiebaClientSession CreateSession(ForumLookupTestTransport transport, TiebaTransportMode mode,
        ITiebaWsCore ws)
    {
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid(ForumName, ForumId);
        var options = new TiebaOptions { TransportMode = mode, Bduss = ValidBduss, Stoken = Stoken };
        var session = new TiebaClientSession(options, new HttpCore(options, transport.CreateClient("posts")), ws);
        session.UpdateClientIdentifiers("fixture-client", "fixture-sample");
        session.UpdateZId("fixture-zid");
        var account = session.RequireAuthenticatedAccount("posts");
        account.AndroidId = "0123456789abcdef";
        account.CuidGalaxy2 = "fixture-galaxy";
        account.C3Aid = "fixture-c3";
        return session;
    }

    private static ThreadModule CreateModule(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        var identities = new ForumIdentityResolver(dispatcher, new ForumInfoCache());
        return new ThreadModule(new ThreadProtocol(dispatcher, identities, new ForumProtocol(dispatcher, identities)));
    }

    private static void ExpectPost(ForumLookupTestTransport transport, AddPostResIdl response, string? name)
    {
        transport.Expect(PostPath, async (request, token) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("?cmd=309731", request.RequestUri!.Query);
            Assert.Contains("protobuf", request.Headers.GetValues("x_bd_data_type"));
            var payload = await MultipartProtobuf.ReadAsync(request, token);
            var body = await request.Content!.ReadAsByteArrayAsync(token);
            var header = "Content-Disposition: form-data; name=\"data\"; filename=\"file\"\r\n"u8;
            Assert.IsGreaterThanOrEqualTo(0, body.AsSpan().IndexOf(header));
            AssertPost(payload, name);
            return new HttpResponseMessage { Content = new ByteArrayContent(response.ToByteArray()) };
        });
    }

    private static void AssertPost(byte[] payload, string? name)
    {
        var data = AddPostReqIdl.Parser.ParseFrom(payload).Data;
        Assert.AreEqual(ForumName, data.Kw);
        Assert.AreEqual("246810", data.Fid);
        Assert.AreEqual("246810", data.FromFourmId);
        Assert.AreEqual("1357911", data.Tid);
        Assert.AreEqual(Content, data.Content);
        Assert.AreEqual(name ?? "", data.NameShow);
        Assert.AreEqual("3", data.PostFrom);
        Assert.AreEqual("1", data.Anonymous);
        Assert.AreEqual("12", data.VcodeTag);
        Assert.AreEqual("1", data.NewVcode);

        var common = data.Common;
        Assert.AreEqual(ValidBduss, common.BDUSS);
        Assert.AreEqual(Stoken, common.Stoken);
        Assert.AreEqual("fixture-tbs", common.Tbs);
        Assert.AreEqual("fixture-client", common.ClientId);
        Assert.AreEqual("fixture-sample", common.SampleId);
        Assert.AreEqual("fixture-zid", common.ZId);
        Assert.AreEqual("0123456789abcdef", common.AndroidId);
        Assert.AreEqual("fixture-galaxy", common.Cuid);
        Assert.AreEqual("fixture-galaxy", common.CuidGalaxy2);
        Assert.AreEqual("fixture-c3", common.C3Aid);
        Assert.AreEqual("12.35.1.0", common.ClientVersion);
        Assert.AreEqual(2, common.ClientType);
        Assert.IsGreaterThan(0L, common.Timestamp);
        Assert.AreEqual(2_592_000_000L, common.Timestamp - common.ActiveTimestamp);
        Assert.AreEqual(common.ActiveTimestamp, common.FirstInstallTime);
        Assert.AreEqual(common.ActiveTimestamp, common.LastUpdateTime);
        // 日期来自另一次 UTC 读取，允许两次读取之间跨日。
        Assert.IsTrue(DateOnly.TryParseExact(common.EventDay, "yyyyMMdd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _));
    }
}
