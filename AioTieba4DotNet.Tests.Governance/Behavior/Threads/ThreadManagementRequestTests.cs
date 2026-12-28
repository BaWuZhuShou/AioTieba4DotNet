#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Api.DelThread;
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
public sealed class ThreadManagementRequestTests
{
    private const string DeleteThreadPath = "/c/c/bawu/delthread";
    private const string DeletePostPath = "/c/c/bawu/delpost";
    private const string TopPath = "/c/c/bawu/committop";
    private const string MovePath = "/c/c/bawu/moveTabThread";
    private const string RecommendPath = "/c/c/bawu/pushRecomToPersonalized";
    private const string PrivacyPath = "/c/c/thread/setPrivacy";
    private const string TabPath = "/c/f/forum/searchPostForum";
    private const string Denied = """{"error_code":403,"error_msg":"拒绝管理","no":401,"error":"其他错误"}""";

    [TestMethod]
    public async Task SingleDeletionDistinguishesThreadFromPost()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        ExpectLoginAndForum(transport);
        transport.ExpectJson(DeleteThreadPath, SuccessBody, fields =>
        {
            AssertModerationFields(fields);
            Assert.AreEqual("0", fields["is_frs_mask"]);
            Assert.DoesNotContain("pid", fields.Keys);
        });
        transport.ExpectJson(DeletePostPath, SuccessBody, fields =>
        {
            AssertModerationFields(fields);
            Assert.AreEqual("303", fields["pid"]);
            Assert.DoesNotContain("is_frs_mask", fields.Keys);
        });

        Assert.IsTrue(await client.Threads.DelThreadAsync(ForumName, 202));
        Assert.IsTrue(await client.Threads.DelPostAsync(ForumName, 202, 303));

        transport.AssertComplete(LoginPath, FidPath, DeleteThreadPath, DeletePostPath);
    }

    [TestMethod]
    public async Task RawThreadDeletionCanRequestMaskWithoutChangingPublicDeletion()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("delete"));
        http.SetAccount(new SessionAccount(ValidBduss) { Tbs = "fixture-tbs" });
        transport.ExpectJson(DeleteThreadPath, SuccessBody, fields =>
        {
            AssertModerationFields(fields);
            Assert.AreEqual("1", fields["is_frs_mask"]);
        });

        Assert.IsTrue(await new DelThread(http).RequestAsync(101, 202, isHide: true));

        transport.AssertComplete(DeleteThreadPath);
    }

    [TestMethod]
    public async Task RemovingFeaturedStatusOmitsCategoryAndSetFlag()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        ExpectLoginAndForum(transport);
        transport.ExpectJson(GoodPath, SuccessBody, fields =>
        {
            AssertModerationFields(fields);
            Assert.AreEqual(ForumName, fields["word"]);
            Assert.DoesNotContain("cid", fields.Keys);
            Assert.DoesNotContain("ntn", fields.Keys);
        });

        Assert.IsTrue(await client.Threads.UngoodAsync(ForumName, 202));

        transport.AssertComplete(LoginPath, FidPath, GoodPath);
    }

    [TestMethod]
    [DataRow(false, "0")]
    [DataRow(true, "1")]
    public async Task TopAndUntopKeepMembershipIndependentOfSetFlag(bool vip, string member)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        ExpectLoginAndForum(transport);
        transport.ExpectJson(TopPath, SuccessBody, fields => AssertTop(fields, "set"));
        transport.ExpectJson(TopPath, SuccessBody, fields => AssertTop(fields, ""));

        Assert.IsTrue(await client.Threads.TopAsync(ForumName, 202, vip));
        Assert.IsTrue(await client.Threads.UntopAsync(ForumName, 202, vip));

        transport.AssertComplete(LoginPath, FidPath, TopPath, TopPath);

        void AssertTop(Dictionary<string, string> fields, string flag)
        {
            AssertModerationFields(fields);
            Assert.AreEqual(ForumName, fields["word"]);
            Assert.AreEqual(member, fields["is_member_top"]);
            Assert.AreEqual(flag, fields["ntn"]);
        }
    }

    [TestMethod]
    public async Task MoveKeepsSourceAndTargetInOneThreadRecord()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        ExpectLoginAndForum(transport);
        transport.ExpectJson(MovePath, SuccessBody, fields =>
        {
            Assert.AreEqual(ValidBduss, fields["BDUSS"]);
            Assert.IsFalse(string.IsNullOrWhiteSpace(fields["sign"]));
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual("12.64.1.1", fields["_client_version"]);
            Assert.AreEqual("101", fields["forum_id"]);
            Assert.AreEqual("""[{"thread_id":202,"from_tab_id":7,"to_tab_id":9}]""", fields["threads"]);
        });

        Assert.IsTrue(await client.Threads.MoveAsync(ForumName, 202, toTabId: 9, fromTabId: 7));

        transport.AssertComplete(LoginPath, FidPath, MovePath);
    }

    [TestMethod]
    public async Task PrivacySwitchUsesBothIdsWithoutLoadingTbs()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid(ForumName, 101);
        transport.ExpectJson(PrivacyPath, SuccessBody, fields => AssertPrivacy(fields, "1"));
        transport.ExpectJson(PrivacyPath, SuccessBody, fields => AssertPrivacy(fields, "0"));

        Assert.IsTrue(await client.Threads.SetThreadPrivacyAsync(ForumName, 202, 303));
        Assert.IsTrue(await client.Threads.SetThreadPrivacyAsync(ForumName, 202, 303, isPrivate: false));

        transport.AssertComplete(FidPath, PrivacyPath, PrivacyPath);

        static void AssertPrivacy(Dictionary<string, string> fields, string hide)
        {
            AssertBdussOnly(fields);
            Assert.AreEqual("303", fields["post_id"]);
            Assert.AreEqual(hide, fields["is_hide"]);
        }
    }

    [TestMethod]
    public async Task RecommendRequiresConfirmedPushWithoutLoadingTbs()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid(ForumName, 101);
        transport.ExpectJson(RecommendPath, """{"error_code":0,"data":{"is_push_success":1}}""", AssertBdussOnly);

        Assert.IsTrue(await client.Threads.RecommendAsync(ForumName, 202));

        transport.AssertComplete(FidPath, RecommendPath);
    }

    [TestMethod]
    [DataRow(Denied, 403, "拒绝管理")]
    [DataRow("""{"error_code":0,"data":{"is_push_success":0,"msg":"推荐次数已满"}}""", 1, "推荐次数已满")]
    [DataRow("""{"error_code":0,"data":{"is_push_success":2,"msg":null}}""", 1, "Recommend failed.")]
    [DataRow("""{"error_code":0,"data":{}}""", 1, "Recommend failed.")]
    [DataRow(SuccessBody, 1, "Recommend failed.")]
    public async Task RecommendReportsServerOrPushErrorWithoutReplay(string body, int code, string message)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid(ForumName, 101);
        transport.ExpectJson(RecommendPath, body, AssertBdussOnly);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Threads.RecommendAsync(ForumName, 202));

        Assert.AreEqual(code, error.Code);
        Assert.Contains(message, error.Message);
        transport.AssertComplete(FidPath, RecommendPath);
    }

    [TestMethod]
    public async Task RejectedManagementWritesPreserveAppErrorsWithoutReplay()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var threads = client.Threads;
        ExpectLoginAndForum(transport);

        await AssertDeniedAsync(DeleteThreadPath, () => threads.DelThreadAsync(ForumName, 202));
        await AssertDeniedAsync(DeletePostPath, () => threads.DelPostAsync(ForumName, 202, 303));
        await AssertDeniedAsync(GoodPath, () => threads.UngoodAsync(ForumName, 202));
        await AssertDeniedAsync(TopPath, () => threads.TopAsync(ForumName, 202));
        await AssertDeniedAsync(TopPath, () => threads.UntopAsync(ForumName, 202));
        await AssertDeniedAsync(MovePath, () => threads.MoveAsync(ForumName, 202, 9));
        await AssertDeniedAsync(PrivacyPath, () => threads.SetThreadPrivacyAsync(ForumName, 202, 303));

        transport.AssertComplete(LoginPath, FidPath, DeleteThreadPath, DeletePostPath, GoodPath, TopPath,
            TopPath, MovePath, PrivacyPath);

        async Task AssertDeniedAsync(string path, Func<Task> operation)
        {
            transport.ExpectJson(path, Denied);
            var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(operation);
            Assert.AreEqual(403, error.Code);
            Assert.Contains("拒绝管理", error.Message);
        }
    }

    [TestMethod]
    public async Task FailedLoginStopsBeforeForumLookupAndWrite()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, """{"error_code":401,"error_msg":"登录失败"}""");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Threads.MoveAsync(ForumName, 202, 9));

        Assert.AreEqual(401, error.Code);
        transport.AssertComplete(LoginPath);
    }

    [TestMethod]
    public async Task MissingAuthenticationStopsBeforeForumResolution()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var threads = client.Threads;
        Task[] operations =
        [
            threads.DelThreadAsync(ForumName, 202), threads.DelPostAsync(ForumName, 202, 303),
            threads.TopAsync(ForumName, 202), threads.UntopAsync(ForumName, 202),
            threads.UngoodAsync(ForumName, 202), threads.MoveAsync(ForumName, 202, 9),
            threads.RecommendAsync(ForumName, 202), threads.SetThreadPrivacyAsync(ForumName, 202, 303),
            threads.GetTabMapAsync(ForumName), threads.GetTabMapAsync(101UL)
        ];
        foreach (var operation in operations)
            await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => operation);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task InvalidTabOrPrivacyTargetPrecedesAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var threads = client.Threads;

        var name = await Assert.ThrowsExactlyAsync<ArgumentException>(() => threads.GetTabMapAsync(" "));
        Assert.AreEqual("fname", name.ParamName);
        await AssertInvalidAsync(threads.GetTabMapAsync(0UL), "fid", 0UL);
        await AssertInvalidAsync(threads.MoveAsync(ForumName, 202, 0), "toTabId", 0);
        await AssertInvalidAsync(threads.SetThreadPrivacyAsync(ForumName, 0, 0), "tid", 0L);
        await AssertInvalidAsync(threads.SetThreadPrivacyAsync(ForumName, 202, 0), "pid", 0L);
        transport.AssertComplete();

        static async Task AssertInvalidAsync(Task operation, string parameter, object value)
        {
            var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => operation);
            Assert.AreEqual(parameter, error.ParamName);
            Assert.AreEqual(value, error.ActualValue);
        }
    }

    [TestMethod]
    public async Task CancellationPrecedesManagementValidationAndAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var threads = client.Threads;
        var token = new CancellationToken(true);
        Task[] operations =
        [
            threads.DelThreadAsync(ForumName, 202, token), threads.DelPostAsync(ForumName, 202, 303, token),
            threads.TopAsync(ForumName, 202, cancellationToken: token),
            threads.UntopAsync(ForumName, 202, cancellationToken: token),
            threads.UngoodAsync(ForumName, 202, token), threads.MoveAsync(ForumName, 202, 0, cancellationToken: token),
            threads.RecommendAsync(ForumName, 202, token),
            threads.SetThreadPrivacyAsync(ForumName, 0, 0, cancellationToken: token),
            threads.GetTabMapAsync("", token), threads.GetTabMapAsync(0UL, token)
        ];
        foreach (var operation in operations)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => operation);
            Assert.AreEqual(token, error.CancellationToken);
        }
        transport.AssertComplete();
    }

    private static void ExpectLoginAndForum(ForumLookupTestTransport transport)
    {
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid(ForumName, 101);
    }

    private static void AssertModerationFields(Dictionary<string, string> fields)
    {
        Assert.AreEqual(ValidBduss, fields["BDUSS"]);
        Assert.IsFalse(string.IsNullOrWhiteSpace(fields["sign"]));
        Assert.AreEqual("fixture-tbs", fields["tbs"]);
        Assert.AreEqual("101", fields["fid"]);
        Assert.AreEqual("202", fields["z"]);
    }

    private static void AssertBdussOnly(Dictionary<string, string> fields)
    {
        Assert.AreEqual(ValidBduss, fields["BDUSS"]);
        Assert.IsFalse(string.IsNullOrWhiteSpace(fields["sign"]));
        Assert.DoesNotContain("tbs", fields.Keys);
        Assert.AreEqual("101", fields["forum_id"]);
        Assert.AreEqual("202", fields["thread_id"]);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.Auto)]
    public async Task TabMapResolvesIdBeforeHttpAndFallsBackOnlyAfterFailedWarmup(TiebaTransportMode mode)
    {
        using var transport = new ForumLookupTestTransport();
        var attempts = 0;
        var ws = new TransportParityRecordingWsCore(_ =>
        {
            transport.AssertComplete(DetailPath);
            transport.Expect(TabPath, RespondWithTabsAsync);
            attempts++;
            throw new TiebaWebSocketUnavailableException("offline");
        });
        var options = new TiebaOptions { Bduss = ValidBduss, TransportMode = mode };
        using var http = new HttpCore(options, transport.CreateClient("tabs"));
        using var session = new TiebaClientSession(options, http, ws);
        transport.ExpectDetail(101, 101, ForumName);
        if (mode == TiebaTransportMode.Http)
            transport.Expect(TabPath, RespondWithTabsAsync);

        var tabs = await CreateModule(session).GetTabMapAsync(101UL);

        Assert.AreEqual(2, tabs.Count);
        Assert.AreEqual(7, tabs["讨论"]);
        Assert.AreEqual(9, tabs["攻略"]);
        Assert.AreEqual(mode == TiebaTransportMode.Auto ? 1 : 0, attempts);
        transport.AssertComplete(DetailPath, TabPath);
    }

    private static async Task<HttpResponseMessage> RespondWithTabsAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.AreEqual("http://tiebac.baidu.com/c/f/forum/searchPostForum?cmd=309466",
            request.RequestUri!.AbsoluteUri);
        Assert.Contains("protobuf", request.Headers.GetValues("x_bd_data_type"));
        var payload = await MultipartProtobuf.ReadAsync(request, ct);
        var body = await request.Content!.ReadAsByteArrayAsync(ct);
        var header = "Content-Disposition: form-data; name=\"data\"; filename=\"file\"\r\n"u8;
        Assert.IsGreaterThanOrEqualTo(0, body.AsSpan().IndexOf(header));
        AssertTabQuery(payload);
        return new HttpResponseMessage { Content = new ByteArrayContent(TabResponse().ToByteArray()) };
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AutoQueriesTabsByNameOnceWithoutHttpEvenOnBusinessError(bool denied)
    {
        using var transport = new ForumLookupTestTransport();
        var response = TabResponse();
        if (denied)
            response.Error = new Error { Errorno = 403, Errmsg = "拒绝读取" };
        var ws = new RecordingWsCore(() => CreateWsResponse(response.ToByteArray()));
        var options = new TiebaOptions { Bduss = ValidBduss, TransportMode = TiebaTransportMode.Auto };
        using var http = new HttpCore(options, transport.CreateClient("tabs"));
        using var session = new TiebaClientSession(options, http, ws);

        var result = CreateModule(session).GetTabMapAsync(ForumName);
        if (denied)
        {
            var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => result);
            Assert.AreEqual(403, error.Code);
            Assert.Contains("拒绝读取", error.Message);
        }
        else
        {
            var tabs = await result;
            Assert.AreEqual(2, tabs.Count);
            Assert.AreEqual(7, tabs["讨论"]);
            Assert.AreEqual(9, tabs["攻略"]);
        }

        Assert.AreEqual(1, ws.ConnectCount);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(309466, ws.LastCommand);
        AssertTabQuery(ws.LastWsData);
        transport.AssertComplete();
    }

    private static ThreadModule CreateModule(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        var identities = new ForumIdentityResolver(dispatcher, new ForumInfoCache());
        return new ThreadModule(new ThreadProtocol(dispatcher, identities, new ForumProtocol(dispatcher, identities)));
    }

    private static void AssertTabQuery(byte[] payload)
    {
        var data = SearchPostForumReqIdl.Parser.ParseFrom(payload).Data;
        Assert.AreEqual(ForumName, data.Fname);
        Assert.AreEqual(ValidBduss, data.Common.BDUSS);
        Assert.AreEqual("12.64.1.1", data.Common.ClientVersion);
        Assert.AreEqual("", data.Common.Tbs);
    }

    private static SearchPostForumResIdl TabResponse() => new()
    {
        Error = new Error(),
        Data = new SearchPostForumResIdl.Types.DataRes
        {
            ExactMatch = new SearchPostForumResIdl.Types.DataRes.Types.SearchForum
            {
                ForumId = 101,
                ForumName = ForumName,
                TabInfo =
                {
                    new FrsTabInfo { TabId = 7, TabName = "讨论" },
                    new FrsTabInfo { TabId = 9, TabName = "攻略" }
                }
            }
        }
    };
}
