#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Api.DislikeForum;
using AioTieba4DotNet.Api.GetCid;
using AioTieba4DotNet.Api.GetFollowForums;
using AioTieba4DotNet.Api.GetSelfFollowForums;
using AioTieba4DotNet.Api.SignGrowth;
using AioTieba4DotNet.Api.UndislikeForum;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Behavior.Messages;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

[TestClass]
public sealed class ForumAccountRequestTests
{
    private const string SignPath = "/c/c/forum/sign";
    private const string BatchSignPath = "/c/c/forum/msign";
    private const string GrowthPath = "/mo/q/usergrowth/commitUGTaskInfo";
    private const string FollowListPath = "/c/f/forum/like";
    private const string SelfListPath = "/c/f/forum/forumGuide";
    private const string LegacyListPath = "/mg/o/getForumHome";
    private const string DislikeListPath = "/c/u/user/getDislikeList";
    private static readonly string Bduss = new('b', 192);

    [TestMethod]
    [DataRow("""{"error_code":0}""", -1)]
    [DataRow("""{"error_code":0,"forum":null}""", -1)]
    [DataRow("""{"error_code":402,"error_msg":"denied","forum":{"id":91,"name":"sample"}}""", 402)]
    public async Task ForumLookupDoesNotCacheFailures(string body, int code)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectJson(ForumPath, body, fields => Assert.AreEqual("sample", fields["kw"]));
        transport.ExpectFid("sample", 17);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Forums.GetForumAsync("sample"));

        Assert.AreEqual(code, error.Code);
        Assert.AreEqual(17UL, await client.Forums.GetFidAsync("sample"));
        Assert.AreEqual("sample", await client.Forums.GetFnameAsync(17));
        Assert.AreEqual(17UL, await client.Forums.GetFidAsync("sample"));
        transport.AssertComplete(ForumPath, FidPath);
    }

    [TestMethod]
    public async Task MissingAccountBlocksWritesListsAndCategoryIdentityLookup()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;

        Task[] operations =
        [
            forums.SignAsync("sample"), forums.SignForumsAsync(), forums.SignGrowthAsync(),
            forums.GetFollowForumsAsync(42), forums.GetSelfFollowForumsAsync(), forums.GetSelfFollowForumsV1Async(),
            forums.GetDislikeForumsAsync(), forums.GetCidAsync(17UL, "news")
        ];
        foreach (var operation in operations)
            await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => operation);

        transport.AssertComplete();
    }

    [TestMethod]
    public async Task ValidationRejectsInvalidUserAndPagingBeforeAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;

        var user = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => forums.GetFollowForumsAsync(0, 0));
        Assert.AreEqual("userId", user.ParamName);
        var page = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => forums.GetSelfFollowForumsAsync(0));
        Assert.AreEqual("pn", page.ParamName);
        var size = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => forums.GetDislikeForumsAsync(1, 0));
        Assert.AreEqual("rn", size.ParamName);
        var name = await Assert.ThrowsExactlyAsync<ArgumentException>(() => forums.SignAsync(" "));
        Assert.AreEqual("fname", name.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow("""{"error_code":0}""", 0)]
    [DataRow("""{"error_code":0,"cates":null}""", 0)]
    [DataRow("""{"error_code":0,"cates":[{},{"class_name":"News","class_id":4}]}""", 0)]
    [DataRow("""{"error_code":0,"cates":[{"class_name":"news"}]}""", 0)]
    [DataRow("""{"error_code":0,"cates":[{"class_name":"news","class_id":null}]}""", 0)]
    [DataRow("""{"error_code":0,"cates":[{"class_name":"News","class_id":4},{"class_name":"news","class_id":8}]}""", 8)]
    public async Task CategoryByIdResolvesNameAndMatchesExactCategory(string body, int expected)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectDetail(17, 17, "sample");
        transport.ExpectJson(CategoriesPath, body, fields =>
        {
            Assert.AreEqual(Bduss, fields["BDUSS"]);
            Assert.AreEqual("sample", fields["word"]);
        });

        Assert.AreEqual(expected, await client.Forums.GetCidAsync(17UL, "news"));
        Assert.AreEqual(17UL, await client.Forums.GetFidAsync("sample"));
        transport.AssertComplete(DetailPath, CategoriesPath);
    }

    [TestMethod]
    public async Task FailedLoginPreventsSignAndNextCallPreparesTbsOnceForBothWrites()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, """{"error_code":401,"error_msg":"expired"}""");
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(SignPath, """{"error_code":0,"user_info":{"sign_bonus_point":2}}""", fields =>
        {
            Assert.AreEqual(Bduss, fields["BDUSS"]);
            Assert.AreEqual("sample", fields["kw"]);
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual("12.64.1.1", fields["_client_version"]);
            Assert.AreEqual("a8177abd5f0f622f78b79d34c8f928c2", fields["sign"]);
        });
        transport.ExpectJson(GrowthPath, """{"no":0}""", fields =>
        {
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual("page_sign", fields["act_type"]);
            Assert.AreEqual("-", fields["cuid"]);
        });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Forums.SignAsync("sample"));
        Assert.AreEqual(401, error.Code);
        Assert.IsTrue(await client.Forums.SignAsync("sample"));
        Assert.IsTrue(await client.Forums.SignGrowthAsync());
        transport.AssertComplete(LoginPath, LoginPath, SignPath, GrowthPath);
    }

    [TestMethod]
    [DataRow("""{"error_code":0}""")]
    [DataRow("""{"error_code":0,"user_info":{}}""")]
    [DataRow("""{"error_code":0,"user_info":{"sign_bonus_point":null}}""")]
    [DataRow("""{"error_code":0,"user_info":{"sign_bonus_point":0}}""")]
    public async Task MissingOrZeroBonusRejectsSignWithoutResending(string body)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(SignPath, body);

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => client.Forums.SignAsync("sample"));
        transport.AssertComplete(LoginPath, SignPath);
    }

    [TestMethod]
    public async Task GrowthSignRequiresTbsAndReportsWebErrorOnce()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(GrowthPath, """{"no":31,"error":"rejected"}""",
            fields => Assert.AreEqual("fixture-tbs", fields["tbs"]));

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Forums.SignGrowthAsync());

        Assert.AreEqual(31, error.Code);
        Assert.Contains("rejected", error.Message);
        transport.AssertComplete(LoginPath, GrowthPath);
    }

    [TestMethod]
    public async Task BatchSignWithoutNestedErrorSucceedsWithoutTbs()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(BatchSignPath, SuccessBody, fields =>
        {
            Assert.AreEqual("hybrid", fields["subapp_type"]);
            Assert.AreEqual("12.64.1.1", fields["_client_version"]);
        });

        Assert.IsTrue(await client.Forums.SignForumsAsync());
        transport.AssertComplete(BatchSignPath);
    }

    [TestMethod]
    [DataRow("""{"error_code":0,"error":{"errno":57,"errmsg":"quota"}}""", "quota")]
    [DataRow("""{"error_code":0,"error":{"errno":57}}""", "")]
    public async Task BatchSignPropagatesNestedErrorWithoutRetry(string body, string message)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(BatchSignPath, body);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Forums.SignForumsAsync());

        Assert.AreEqual(57, error.Code);
        Assert.AreEqual($"Code: 57, Message: {message}", error.Message);
        transport.AssertComplete(BatchSignPath);
    }

    [TestMethod]
    public async Task FollowFailureWithoutMessageDoesNotDiscardResolvedIdOrResend()
    {
        const string path = "/c/c/forum/like";
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid("sample", 17);
        transport.ExpectJson(path, """{"error_code":0,"error":{"errno":51,"errmsg":null}}""", fields =>
        {
            Assert.AreEqual(Bduss, fields["BDUSS"]);
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual("17", fields["fid"]);
        });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Forums.FollowAsync("sample"));

        Assert.AreEqual(51, error.Code);
        Assert.AreEqual("Code: 51, Message: ", error.Message);
        Assert.AreEqual(17UL, await client.Forums.GetFidAsync("sample"));
        transport.AssertComplete(LoginPath, FidPath, path);
    }

    [TestMethod]
    public async Task FollowListSendsUserAndPageWithoutTbsAndCombinesBothGroups()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(FollowListPath, """
            {"error_code":0,"forum_list":{
              "gconforum":[{"id":12,"name":"second","level_id":2,"cur_score":300}],
              "non-gconforum":[{"id":11,"name":"first","level_id":3,"cur_score":400}]
            },"has_more":1}
            """, fields =>
        {
            Assert.AreEqual(Bduss, fields["BDUSS"]);
            Assert.AreEqual("12.64.1.1", fields["_client_version"]);
            Assert.AreEqual("4294967297", fields["friend_uid"]);
            Assert.AreEqual("3", fields["page_no"]);
            Assert.AreEqual("14", fields["page_size"]);
        });

        var page = await client.Forums.GetFollowForumsAsync(4294967297L, 3, 14);

        Assert.HasCount(2, page);
        Assert.AreEqual((11UL, "first", 3, 400), (page[0].Fid, page[0].Fname, page[0].Level, page[0].Exp));
        Assert.AreEqual((12UL, "second"), (page[1].Fid, page[1].Fname));
        Assert.IsTrue(page.HasMore);
        transport.AssertComplete(FollowListPath);
    }

    [TestMethod]
    public async Task LegacyListUsesQueryAndOnlyCurrentListPreparesTbs()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.Expect(LegacyListPath, (request, _) =>
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("http://tieba.baidu.com/mg/o/getForumHome?pn=2&rn=16", request.RequestUri!.AbsoluteUri);
            return Task.FromResult(JsonResponse("""
                {"errno":0,"data":{"like_forum":{
                  "list":[{"forum_id":34,"forum_name":"legacy","level_id":8}],
                  "page":{"cur_page":2,"total_page":4}
                }}}
                """));
        });
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(SelfListPath, """
            {"error_code":0,"like_forum":[{"forum_id":51,"forum_name":"current","level_id":9,"is_sign":1}],
             "like_forum_has_more":0}
            """, fields =>
        {
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual("3", fields["sort_type"]);
            Assert.AreEqual("3", fields["call_from"]);
            Assert.AreEqual("4", fields["page_no"]);
            Assert.AreEqual("18", fields["res_num"]);
        });

        var legacy = await client.Forums.GetSelfFollowForumsV1Async(2, 16);
        var current = await client.Forums.GetSelfFollowForumsAsync(4, 18);

        var oldForum = legacy.Single();
        Assert.AreEqual((34UL, "legacy", 8), (oldForum.Fid, oldForum.Fname, oldForum.Level));
        Assert.AreEqual((2, 4), (legacy.Page.CurrentPage, legacy.Page.TotalPage));
        Assert.IsTrue(legacy.HasMore);
        Assert.IsTrue(legacy.Page.HasPrevious);
        var forum = current.Single();
        Assert.AreEqual((51UL, "current", 9), (forum.Fid, forum.Fname, forum.Level));
        Assert.IsTrue(forum.IsSigned);
        Assert.IsFalse(current.HasMore);
        transport.AssertComplete(LegacyListPath, LoginPath, SelfListPath);
    }

    [TestMethod]
    [DataRow("""{"errno":0}""", -1)]
    [DataRow("""{"errno":0,"data":{"like_forum":null}}""", -1)]
    [DataRow("""{"errno":39,"errmsg":"denied"}""", 39)]
    public async Task LegacyListDistinguishesMissingDataFromServiceFailure(string body, int code)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LegacyListPath, body);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Forums.GetSelfFollowForumsV1Async());

        Assert.AreEqual(code, error.Code);
        transport.AssertComplete(LegacyListPath);
    }

    [TestMethod]
    public async Task RawBlankCategoryAndGrowthActionStopBeforeTransport()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("raw"));
        Assert.AreEqual(0, await new GetCid(http).RequestAsync("sample", "  "));
        var error = await Assert.ThrowsExactlyAsync<ArgumentException>(() => new SignGrowth(http).RequestAsync(" "));
        Assert.AreEqual("actType", error.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task RawListsAndGrowthSignWithoutAccountSendEmptyCredentials()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("raw"));
        transport.ExpectJson(FollowListPath, SuccessBody, fields => Assert.IsEmpty(fields["BDUSS"]));
        transport.ExpectJson(SelfListPath, SuccessBody, fields => Assert.IsEmpty(fields["tbs"]));
        transport.ExpectJson(GrowthPath, """{"no":0}""", fields => Assert.IsEmpty(fields["tbs"]));

        Assert.IsEmpty(await new GetFollowForums(http).RequestAsync(42, 1, 10));
        Assert.IsEmpty(await new GetSelfFollowForums(http).RequestAsync(1, 10));
        Assert.IsTrue(await new SignGrowth(http).RequestAsync("page_sign"));
        transport.AssertComplete(FollowListPath, SelfListPath, GrowthPath);
    }

    [TestMethod]
    public async Task RawDislikeWritesWithoutAnAccountSendEmptyCredentialsAndSurfaceRejection()
    {
        const string dislike = "/c/c/excellent/submitDislike";
        const string undo = "/c/c/excellent/submitCancelDislike";
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("raw"));
        transport.ExpectJson(dislike, """{"error_code":61}""", fields => Assert.IsEmpty(fields["BDUSS"]));
        transport.ExpectJson(undo, """{"error_code":62}""", fields =>
        {
            Assert.IsEmpty(fields["BDUSS"]);
            Assert.IsEmpty(fields["cuid"]);
            Assert.AreEqual("17", fields["forum_id"]);
        });

        var submit = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => new DislikeForum(http).RequestAsync(17));
        var cancel = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => new UndislikeForum(http).RequestAsync(17));

        Assert.AreEqual(61, submit.Code);
        Assert.AreEqual(62, cancel.Code);
        transport.AssertComplete(dislike, undo);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.Auto)]
    public async Task DislikeListSendsSameAuthenticatedPageOverHttpAndWebSocket(TiebaTransportMode mode)
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport, mode);
        var forums = CreateForums(session);
        using var source = new CancellationTokenSource();
        var response = new GetDislikeListResIdl
        {
            Error = new Error(),
            Data = new GetDislikeListResIdl.Types.DataRes
            {
                CurPage = 3, HasMore = 1,
                ForumList =
                {
                    new ForumList { ForumId = 17, ForumName = "sample", MemberCount = 9, PostNum = 71, ThreadNum = 5 }
                }
            }
        };
        if (mode == TiebaTransportMode.Http)
            ExpectDislikeListHttp(transport, response);
        else
            socket.Expect(309692, _ => response);

        var page = await forums.GetDislikeForumsAsync(3, 16, source.Token);

        var forum = page.Single();
        Assert.AreEqual((17UL, "sample", 9), (forum.Fid, forum.Fname, forum.MemberNum));
        Assert.AreEqual((71L, 5L), (forum.PostNum, forum.ThreadNum));
        Assert.IsFalse(forum.IsFollowed);
        Assert.AreEqual(3, page.Page.CurrentPage);
        Assert.IsTrue(page.Page.HasPrevious);
        Assert.IsTrue(page.HasMore);
        if (mode == TiebaTransportMode.Http)
        {
            Assert.AreEqual(0, socket.ConnectionCount);
            Assert.IsEmpty(socket.Requests);
            transport.AssertComplete(DislikeListPath);
        }
        else
        {
            Assert.AreEqual(1, socket.ConnectionCount);
            var request = socket.Requests.Single();
            Assert.AreEqual(source.Token, request.Token);
            Assert.IsTrue(request.Encrypt);
            AssertDislikeRequest(request.Data);
            transport.AssertComplete();
        }
        socket.AssertComplete();
    }

    [TestMethod]
    public async Task DislikeListServiceErrorDoesNotRetryOverHttp()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        var forums = CreateForums(session);
        socket.Expect(309692, _ => new GetDislikeListResIdl { Error = new Error { Errorno = 27, Errmsg = "denied" } });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => forums.GetDislikeForumsAsync());

        Assert.AreEqual(27, error.Code);
        Assert.Contains("denied", error.Message);
        var request = GetDislikeListReqIdl.Parser.ParseFrom(socket.Requests.Single().Data).Data;
        Assert.AreEqual((1, 20), (request.Pn, request.Rn));
        socket.AssertComplete();
        transport.AssertComplete();
    }

    private static ForumModule CreateForums(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        var resolver = new ForumIdentityResolver(dispatcher, new ForumInfoCache());
        return new ForumModule(new ForumProtocol(dispatcher, resolver));
    }

    private static void ExpectDislikeListHttp(ForumLookupTestTransport transport, GetDislikeListResIdl response)
    {
        transport.Expect(DislikeListPath, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("http://tiebac.baidu.com/c/u/user/getDislikeList?cmd=309692",
                request.RequestUri!.AbsoluteUri);
            var body = await request.Content!.ReadAsByteArrayAsync(ct);
            var boundary = request.Content.Headers.ContentType!.Parameters.Single(p => p.Name == "boundary").Value!;
            var start = body.AsSpan().IndexOf("\r\n\r\n"u8) + 4;
            var end = body.AsSpan().LastIndexOf(Encoding.ASCII.GetBytes($"\r\n--{boundary.Trim('"')}--"));
            Assert.IsTrue(start >= 4 && end > start);
            AssertDislikeRequest(body[start..end]);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(response.ToByteArray())
            };
        });
    }

    private static void AssertDislikeRequest(byte[] data)
    {
        var page = GetDislikeListReqIdl.Parser.ParseFrom(data).Data;
        Assert.AreEqual(Bduss, page.Common.BDUSS);
        Assert.AreEqual("12.64.1.1", page.Common.ClientVersion);
        Assert.AreEqual((3, 16), (page.Pn, page.Rn));
    }
}
