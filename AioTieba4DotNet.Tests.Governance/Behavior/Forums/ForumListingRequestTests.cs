#nullable enable
using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using AioTieba4DotNet.Api.GetRecomStatus;
using AioTieba4DotNet.Api.GetRoomListByFid;
using AioTieba4DotNet.Api.GetStatistics;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Transport.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

[TestClass]
public sealed class ForumListingRequestTests
{
    private const string RoomPath = "/c/f/chat/getRoomListByFid";
    private const string MemberPath = "/bawu2/platform/listMemberInfo";
    private const string RankPath = "/sign/index";
    private const string StatusPath = "/c/f/bawu/getRecomThreadList";
    private const string StatisticsPath = "/c/f/forum/getforumdata";
    private static readonly string Bduss = new('b', 192);
    private static readonly int[] ExpectedViews = [8, 3, 13];

    [TestMethod]
    [DataRow("""{"error_code":0}""")]
    [DataRow("""{"error_code":0,"data":{}}""")]
    [DataRow("""{"error_code":0,"data":{"list":[]}}""")]
    public async Task RoomQueryPreservesForumIdAndOrigin(string body)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.Expect(RoomPath, async (request, ct) =>
        {
            var uri = request.RequestUri!;
            var form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(ct));
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("/c/f/chat/getRoomListByFid", uri.AbsolutePath);
            Assert.AreEqual("frs", form["call_from"]);
            Assert.AreEqual("17", form["fid"]);
            Assert.AreEqual(Bduss, form["BDUSS"]);
            Assert.AreEqual("12.68.1.0", form["_client_version"]);
            return JsonResponse(body);
        });

        Assert.IsEmpty(await client.Forums.GetRoomListByFidAsync(17));
        transport.AssertComplete(RoomPath);
    }

    [TestMethod]
    public async Task RoomQueryFlattensGroupsInOrderAndSkipsMissingListsAndNonObjects()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(RoomPath, """
            {"error_code":0,"data":{"list":[
              null,{"room_list":[{"id":31,"name":"first"},false,{"id":13}]},
              {},{"room_list":null},{"room_list":[{"id":25,"extra":null}]}
            ]}}
            """);

        var rooms = await client.Forums.GetRoomListByFidAsync(17);

        CollectionAssert.AreEqual(new long[] { 31, 13, 25 }, rooms.Select(room => (long)room["id"]!).ToArray());
        Assert.AreEqual("first", rooms[0]["name"]);
        Assert.IsNull(rooms[2]["extra"]);
        transport.AssertComplete(RoomPath);
    }

    [TestMethod]
    public async Task MissingAccountStopsProtectedListsBeforeForumLookup()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;
        Task[] queries =
        [
            forums.GetMemberUsersAsync(17), forums.GetMemberUsersAsync("sample"), forums.GetRoomListByFidAsync(17),
            forums.GetRecomStatusAsync("sample"), forums.GetStatisticsAsync("sample"),
            forums.GetRecomStatusAsync(17), forums.GetStatisticsAsync(17)
        ];

        foreach (var query in queries)
            await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => query);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task MemberQueryChecksPageThenStokenBeforeLookingUpName()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var forums = client.Forums;

        var page = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => forums.GetMemberUsersAsync(17, 0));
        Assert.AreEqual("pn", page.ParamName);
        var byId = await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => forums.GetMemberUsersAsync(17));
        var byName = await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => forums.GetMemberUsersAsync("sample"));
        Assert.Contains("STOKEN", byId.Message);
        Assert.Contains("STOKEN", byName.Message);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task MemberQueryUsesWebCookiesAndReturnsTheRequestedPage(bool byId)
    {
        using var transport = new ForumLookupTestTransport();
        var stoken = new string('s', 64);
        var services = new ServiceCollection();
        services.AddAioTiebaClient(options =>
        {
            options.Bduss = Bduss;
            options.Stoken = stoken;
            options.TransportMode = TiebaTransportMode.Http;
        });
        services.AddHttpClient(DependencyInjection.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => transport);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var forums = scope.ServiceProvider.GetRequiredService<ITiebaClient>().Forums;
        if (byId) transport.ExpectDetail(17, 17, "sample");
        transport.Expect(MemberPath, (request, _) =>
        {
            AssertWebGet(request, MemberPath, "word=sample&pn=3&ie=utf-8");
            Assert.AreEqual($"BDUSS={Bduss}; STOKEN={stoken}", request.Headers.GetValues("Cookie").Single());
            return Task.FromResult(JsonResponse("""
                <div class="name_wrap"><a title="A&amp;B" href="/home?id=tb.fixture">A</a>
                <span class="level_8"></span></div>
                <div class="tbui_pagination"><li class="active">3</li>(7)</div>
                """));
        });

        var page = byId ? await forums.GetMemberUsersAsync(17, 3) : await forums.GetMemberUsersAsync("sample", 3);

        var member = page.Single();
        Assert.AreEqual(("A&B", "tb.fixture", 8), (member.UserName, member.Portrait, member.Level));
        Assert.AreEqual((3, 7), (page.Page.CurrentPage, page.Page.TotalPage));
        Assert.IsTrue(page.Page.HasPrevious);
        Assert.IsTrue(page.HasMore);
        transport.AssertComplete(byId ? [DetailPath, MemberPath] : [MemberPath]);
    }

    [TestMethod]
    public async Task RankingsResolveIdAndPreserveMonthlyAndDefaultWeeklyQueries()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectDetail(17, 17, "sample");
        transport.Expect(RankPath, (request, _) =>
        {
            AssertWebGet(request, RankPath, "kw=sample&type=3&pn=2&ie=utf-8");
            Assert.IsFalse(request.Headers.Contains("Cookie"));
            return Task.FromResult(JsonResponse("""
                <table><tr class="j_rank_row"><td>1</td><td><a>forum</a></td>
                <td>14</td><td>79</td><td class="no_bawu"></td></tr></table>
                <div class="pagination"><span>2</span><a href="?pn=4">last</a></div>
                """));
        });
        transport.Expect(RankPath, (request, _) =>
        {
            AssertWebGet(request, RankPath, "kw=sample&type=2&pn=1&ie=utf-8");
            return Task.FromResult(JsonResponse("<table></table>"));
        });

        var monthly = await client.Forums.GetRankForumsAsync(17, 2, ForumRankType.Monthly);
        var weekly = await client.Forums.GetRankForumsAsync("sample");

        var forum = monthly.Single();
        Assert.AreEqual(("forum", 14, 79), (forum.Fname, forum.SignNum, forum.MemberNum));
        Assert.IsFalse(forum.HasBaWu);
        Assert.AreEqual((2, 4), (monthly.Page.CurrentPage, monthly.Page.TotalPage));
        Assert.IsTrue(monthly.HasMore);
        Assert.IsEmpty(weekly);
        Assert.IsFalse(weekly.HasMore);
        transport.AssertComplete(DetailPath, RankPath, RankPath);
    }

    [TestMethod]
    public async Task RecommendationQuotaUsesPageSentinelsAndRejectsServiceErrors()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid("sample", 17);
        transport.ExpectJson(StatusPath, """{"error_code":0,"total_recommend_num":8,"used_recommend_num":3}""", form =>
        {
            Assert.AreEqual(Bduss, form["BDUSS"]);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
            Assert.AreEqual("17", form["forum_id"]);
            Assert.AreEqual("1", form["pn"]);
            Assert.AreEqual("0", form["rn"]);
        });
        transport.ExpectJson(StatusPath, """{"error_code":37,"total_recommend_num":8}""",
            form => Assert.AreEqual("19", form["forum_id"]));

        var status = await client.Forums.GetRecomStatusAsync("sample");
        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Forums.GetRecomStatusAsync(19));

        Assert.AreEqual((8, 3), (status.TotalRecommendNum, status.UsedRecommendNum));
        Assert.AreEqual(37, error.Code);
        transport.AssertComplete(FidPath, StatusPath, StatusPath);
    }

    [TestMethod]
    public async Task StatisticsKeepServerOrderAndReturnEmptySeriesForMissingData()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid("sample", 17);
        transport.ExpectJson(StatisticsPath, """
            {"error_code":0,"data":[
              {"group":[{"values":[{"value":99}]},{"values":[{"value":8},{"value":3},{"value":13}]}]},
              {"group":[{},{"values":[{"value":2}]}]}
            ]}
            """, form =>
        {
            Assert.AreEqual(Bduss, form["BDUSS"]);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
            Assert.AreEqual("17", form["forum_id"]);
        });
        transport.ExpectJson(StatisticsPath, SuccessBody, form => Assert.AreEqual("19", form["forum_id"]));

        var data = await client.Forums.GetStatisticsAsync("sample");
        var empty = await client.Forums.GetStatisticsAsync(19);

        CollectionAssert.AreEqual(ExpectedViews, data.View.ToArray());
        Assert.AreEqual(2, data.Thread.Single());
        Assert.IsEmpty(data.NewMember);
        Assert.IsEmpty(empty.View);
        Assert.IsEmpty(empty.Thread);
        transport.AssertComplete(FidPath, StatisticsPath, StatisticsPath);
    }

    [TestMethod]
    public async Task RawQueriesWithoutAccountSendEmptyCredentialsAndPropagateRejection()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("raw"));
        foreach (var path in new[] { StatusPath, StatisticsPath, RoomPath })
            transport.ExpectJson(path, """{"error_code":41}""", form => Assert.IsEmpty(form["BDUSS"]));

        var quota = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => new GetRecomStatus(http).RequestAsync(17));
        var data = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => new GetStatistics(http).RequestAsync(17));
        var rooms = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => new GetRoomListByFid(http).RequestAsync(17));

        Assert.AreEqual((41, 41, 41), (quota.Code, data.Code, rooms.Code));
        transport.AssertComplete(StatusPath, StatisticsPath, RoomPath);
    }

    private static void AssertWebGet(HttpRequestMessage request, string path, string query)
    {
        Assert.AreEqual(HttpMethod.Get, request.Method);
        HttpRequestAddress.AssertMatches(request.RequestUri, "tieba.baidu.com", path, query);
        Assert.AreEqual("gzip, deflate", request.Headers.AcceptEncoding.ToString());
        Assert.IsTrue(request.Headers.CacheControl!.NoCache);
        Assert.StartsWith("aiotieba/", request.Headers.UserAgent.ToString());
    }
}
