#nullable enable
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using AioTieba4DotNet.Api.GetUserContents;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Behavior.Users.UserTestFixture;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Users;

[TestClass]
public sealed class UserContentRequestTests
{
    private const string ContentPath = "/c/u/feed/userpost";

    [TestMethod]
    public async Task RankUsersPreservesEncodingAndPage()
    {
        const string path = "/f/like/furank";
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.Expect(path, (request, _) =>
        {
            var uri = request.RequestUri!;
            var query = HttpUtility.ParseQueryString(uri.Query);
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("/f/like/furank", uri.AbsolutePath);
            Assert.AreEqual("2", query["pn"]);
            Assert.AreEqual("utf-8", query["ie"]);
            Assert.AreEqual("吧名 + &", query["kw"]);
            return Task.FromResult(ForumLookupTestTransport.JsonResponse("""
                <tr class="drl_list_item"><td>11</td><td>访客</td><td><span class="bg_lv5">5</span></td><td>213</td></tr>
                <ul class="p_rank_pager" data-field='{"cur_page":2,"total_num":3}'></ul>
                """));
        });

        var ranking = await client.Users.GetRankUsersAsync("吧名 + &", 2);

        Assert.AreEqual("访客", ranking[0].UserName);
        Assert.AreEqual(5, ranking[0].Level);
        Assert.AreEqual(213, ranking[0].Exp);
        Assert.AreEqual(2, ranking.Page.CurrentPage);
        Assert.IsTrue(ranking.Page.HasMore);
        transport.AssertComplete(path);
    }

    [TestMethod]
    public async Task PostsDefaultToLegacyVersionOverHttpEvenInAutoMode()
    {
        var http = new RecordingHttpCore(ContentResponse().ToByteArray());
        var ws = new RecordingWsCore(() => throw new AssertFailedException());
        using var session = new TiebaClientSession(new TiebaOptions
        {
            Bduss = ValidBduss, TransportMode = TiebaTransportMode.Auto
        }, http, ws);

        var groups = await CreateUsers(session).GetPostsAsync(71);

        Assert.AreEqual(0, ws.ConnectCount);
        Assert.AreEqual(0, ws.SendCount);
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual("/c/u/feed/userpost?cmd=303002", http.LastUri?.PathAndQuery);
        AssertPostRequest(http.LastAppProtoData, 1, 20, "8.9.8.5");
        Assert.AreEqual(28L, groups[0].Fid);
        Assert.AreEqual(90L, groups[0].Tid);
        Assert.AreEqual(92L, groups[0][0].Pid);
        Assert.AreEqual(72L, groups[0][0].User?.UserId);
    }

    [TestMethod]
    public async Task ExplicitPostVersionAndPaginationReachHttpAndTheInternalWebSocketRequest()
    {
        var bytes = ContentResponse().ToByteArray();
        var http = new RecordingHttpCore(bytes);
        var ws = new RecordingWsCore(() => CreateWsResponse(bytes));
        using var session = new TiebaClientSession(new TiebaOptions { Bduss = ValidBduss }, http, ws);

        var groups = await CreateUsers(session).GetPostsAsync(71, 4, 7, "9.1.2.3");
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual(0, ws.SendCount);
        Assert.AreEqual(92L, groups[0][0].Pid);
        AssertPostRequest(http.LastAppProtoData, 4, 7, "9.1.2.3");

        var raw = await new GetPosts(http, ws).RequestWsAsync(71, 4, 7, "9.1.2.3");
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(303002, ws.LastCommand);
        CollectionAssert.AreEqual(http.LastAppProtoData, ws.LastWsData);
        Assert.AreEqual(92L, raw[0][0].Pid);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http, true, 1u, 2)]
    [DataRow(TiebaTransportMode.WebSocketOnly, true, 1u, 2)]
    [DataRow(TiebaTransportMode.WebSocketOnly, false, 4u, 1)]
    [DataRow(TiebaTransportMode.Auto, false, 4u, 1)]
    public async Task ThreadVisibilityAndPageSurviveTransportSelection(TiebaTransportMode mode, bool useDefaults,
        uint page, int viewCard)
    {
        var (threads, request) = await CaptureAsync(mode, ContentResponse(), ContentPath, 303002,
            users => useDefaults ? users.GetThreadsAsync(71) : users.GetThreadsAsync(71, 4, publicOnly: false),
            authenticated: true);

        var data = UserPostReqIdl.Parser.ParseFrom(request).Data;
        Assert.AreEqual(71L, data.UserId);
        Assert.AreEqual(page, data.Pn);
        Assert.AreEqual(0u, data.Rn);
        Assert.AreEqual(1u, data.IsThread);
        Assert.AreEqual(1u, data.NeedContent);
        Assert.AreEqual(viewCard, data.IsViewCard);
        Assert.AreEqual(ValidBduss, data.Common.BDUSS);
        Assert.AreEqual(2, data.Common.ClientType);
        Assert.AreEqual("12.64.1.1", data.Common.ClientVersion);
        Assert.AreEqual(90L, threads[0].Tid);
        Assert.AreEqual(91L, threads[0].Pid);
        Assert.AreEqual("主题", threads[0].Title);
        Assert.AreEqual(72L, threads[0].User?.UserId);
    }

    [TestMethod]
    public async Task ContentErrorsPrecedeMappingAndDoNotReplayOrReplaceSessionState()
    {
        var bytes = new UserPostResIdl { Error = new Error { Errorno = 43, Errmsg = "private" } }.ToByteArray();
        var http = new RecordingHttpCore(bytes);
        var ws = new RecordingWsCore(() => CreateWsResponse(bytes));
        using var session = new TiebaClientSession(new TiebaOptions
        {
            Bduss = ValidBduss, TransportMode = TiebaTransportMode.Auto
        }, http, ws);
        session.UpdateTbs("previous");
        var users = CreateUsers(session);

        var threads = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => users.GetThreadsAsync(71));
        Assert.AreEqual(43, threads.Code);
        Assert.Contains("private", threads.Message);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(0, http.SendAppProtoCount);

        var posts = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => users.GetPostsAsync(71));
        Assert.AreEqual(43, posts.Code);
        Assert.Contains("private", posts.Message);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual("previous", await users.GetTbsAsync());
    }

    [TestMethod]
    public async Task CancellationTakesPrecedenceOverContentAuthenticationBeforeDispatch()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;
        var token = new CancellationToken(canceled: true);
        Task[] canceled =
        [
            users.GetPostsAsync(71, cancellationToken: token),
            users.GetThreadsAsync(71, cancellationToken: token)
        ];
        foreach (var task in canceled)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task);
            Assert.AreEqual(token, error.CancellationToken);
            Assert.IsTrue(task.IsCanceled);
        }

        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.GetPostsAsync(71));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.GetThreadsAsync(71));
        transport.AssertComplete();
    }

    private static void AssertPostRequest(byte[] request, uint pn, uint rn, string version)
    {
        var data = UserPostReqIdl.Parser.ParseFrom(request).Data;
        Assert.AreEqual(71L, data.UserId);
        Assert.AreEqual(pn, data.Pn);
        Assert.AreEqual(rn, data.Rn);
        Assert.AreEqual(1u, data.NeedContent);
        Assert.AreEqual(0u, data.IsThread);
        Assert.AreEqual(0, data.IsViewCard);
        Assert.AreEqual(ValidBduss, data.Common.BDUSS);
        Assert.AreEqual(2, data.Common.ClientType);
        Assert.AreEqual(version, data.Common.ClientVersion);
    }

    private static UserPostResIdl ContentResponse() => new()
    {
        Error = new Error(),
        Data = new UserPostResIdl.Types.DataRes
        {
            PostList =
            {
                new PostInfoList
                {
                    UserId = 72, ForumId = 28, ThreadId = 90, PostId = 91, Title = "主题",
                    Content = { new PostInfoList.Types.PostInfoContent { PostId = 92 } }
                }
            }
        }
    };
}
