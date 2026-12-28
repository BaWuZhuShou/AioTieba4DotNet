#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using AioTieba4DotNet.Models.Admins;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Admins;

[TestClass]
public sealed class AdminLogRequestTests
{
    private const string UserPath = "/bawu2/platform/listUserLog";
    private const string PostPath = "/bawu2/platform/listPostLog";
    private const string Forum = "合成 & 吧";
    private const string Search = "用户 + 甲";
    private static readonly DateTimeOffset Start = new(2024, 1, 1, 8, 0, 0, TimeSpan.FromHours(8));
    private static readonly DateTimeOffset End = new(2023, 12, 31, 19, 5, 0, TimeSpan.FromHours(-5));

    [TestMethod]
    [DataRow(BawuSearchType.User, "post_uname")]
    [DataRow(BawuSearchType.Operator, "op_uname")]
    public async Task LogFilterUsesUtf8AndSelectedPage(BawuSearchType searchType, string field)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.Expect(UserPath, (request, _) =>
        {
            var uri = request.RequestUri!;
            Assert.AreEqual("/bawu2/platform/listUserLog", uri.AbsolutePath);
            AssertFilter(ReadQuery(request), field);
            return Task.FromResult(JsonResponse("""
                <table><tr><td><a href="/home?id=user-p">甲</a></td><td>封禁</td>
                <td>3 天</td><td>乙</td><td>2024-01-01 08:03</td></tr></table>
                """));
        });
        transport.Expect(PostPath, (request, _) =>
        {
            AssertFilter(ReadQuery(request), field);
            return Task.FromResult(JsonResponse("""
                <table><tr><td><div class="post_meta"><a href="/home?id=author">甲</a>
                <time>01-01 08:00</time></div><h1><a href="/p/81#92">回复：主题</a></h1><div>正文</div></td>
                <td>删帖</td><td>乙</td><td>2024-01-01 08:04</td></tr></table>
                """));
        });

        var users = await client.Admins.GetBawuUserLogsAsync(Forum, new BawuUserLogQueryOptions
        {
            PageNumber = 4, SearchType = searchType, SearchValue = Search, OperationType = 7,
            StartTime = Start, EndTime = End
        });
        var posts = await client.Admins.GetBawuPostLogsAsync(Forum, new BawuPostLogQueryOptions
        {
            PageNumber = 4, SearchType = searchType, SearchValue = Search, OperationType = 7,
            StartTime = Start, EndTime = End
        });

        Assert.HasCount(1, users);
        Assert.AreEqual("user-p", users[0].UserPortrait);
        Assert.AreEqual(3, users[0].OperationDurationDays);
        Assert.AreEqual("乙", users[0].OperatorUserName);
        Assert.HasCount(1, posts);
        Assert.AreEqual(81L, posts[0].Tid);
        Assert.AreEqual(92L, posts[0].Pid);
        Assert.AreEqual("删帖", posts[0].OperationType);
        transport.AssertComplete(UserPath, PostPath);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DefaultAndEndOnlyQueriesOmitSearchAndDateParameters(bool endOnly)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        foreach (var path in new[] { UserPath, PostPath })
            transport.Expect(path, (request, _) =>
            {
                var query = ReadQuery(request);
                Assert.AreEqual("1", query["pn"]);
                Assert.AreEqual(3, query.Count);
                return Task.FromResult(JsonResponse("<table></table>"));
            });

        var users = await client.Admins.GetBawuUserLogsAsync(Forum,
            endOnly ? new BawuUserLogQueryOptions { SearchValue = " ", EndTime = End } : null);
        var posts = await client.Admins.GetBawuPostLogsAsync(Forum,
            endOnly ? new BawuPostLogQueryOptions { SearchValue = " ", EndTime = End } : null);

        Assert.IsEmpty(users);
        Assert.IsEmpty(posts);
        transport.AssertComplete(UserPath, PostPath);
    }

    [TestMethod]
    public async Task OpenIntervalsEndAtRequestTimeAndDefaultToAffectedUser()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        ExpectOpenInterval(UserPath, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var users = await client.Admins.GetBawuUserLogsAsync(Forum,
            new BawuUserLogQueryOptions { StartTime = Start, SearchValue = Search });
        ExpectOpenInterval(PostPath, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var posts = await client.Admins.GetBawuPostLogsAsync(Forum,
            new BawuPostLogQueryOptions { StartTime = Start, SearchValue = Search });

        Assert.AreEqual(13, users.Page.TotalCount);
        Assert.AreEqual(13, posts.Page.TotalCount);
        transport.AssertComplete(UserPath, PostPath);

        void ExpectOpenInterval(string path, long before)
        {
            transport.Expect(path, (request, _) =>
            {
                var query = ReadQuery(request);
                Assert.AreEqual("post_uname", query["stype"]);
                Assert.AreEqual(Search, query["svalue"]);
                Assert.AreEqual("1704067200", query["begin"]);
                Assert.IsNull(query["op_type"]);
                Assert.IsTrue(long.TryParse(query["end"], CultureInfo.InvariantCulture, out var end));
                Assert.IsGreaterThanOrEqualTo(before, end);
                Assert.IsLessThanOrEqualTo(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), end);
                return Task.FromResult(JsonResponse("""<div class="breadcrumbs"><em>13</em></div>"""));
            });
        }
    }

    [TestMethod]
    public async Task EqualInstantsAreSentAndInvalidOperationTimesFailParsing()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var sameInstant = new DateTimeOffset(2023, 12, 31, 19, 0, 0, TimeSpan.FromHours(-5));
        transport.ExpectJson(UserPath, """
            <tr><td>甲</td><td>封禁</td><td>3 天</td><td>乙</td><td>invalid</td></tr>
            """, CheckInterval);
        transport.ExpectJson(PostPath, """
            <tr><td><div class="post_meta"><a href="/home?id=author">甲</a><time>01-01 08:00</time></div>
            <h1><a href="/p/81">主题</a></h1><div>正文</div></td><td>删帖</td><td>乙</td><td>invalid</td></tr>
            """, CheckInterval);

        await Assert.ThrowsExactlyAsync<FormatException>(() => client.Admins.GetBawuUserLogsAsync(Forum,
            new() { StartTime = Start, EndTime = sameInstant }));
        await Assert.ThrowsExactlyAsync<FormatException>(() => client.Admins.GetBawuPostLogsAsync(Forum,
            new() { StartTime = Start, EndTime = sameInstant }));
        transport.AssertComplete(UserPath, PostPath);

        static void CheckInterval(Dictionary<string, string> query)
        {
            Assert.AreEqual("1704067200", query["begin"]);
            Assert.AreEqual("1704067200", query["end"]);
        }
    }

    [TestMethod]
    public async Task InvalidFiltersFailBeforeAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var admins = client.Admins;
        await Invalid("pn", () => admins.GetBawuUserLogsAsync(Forum, new() { PageNumber = 0 }));
        await Invalid("pn", () => admins.GetBawuPostLogsAsync(Forum, new() { PageNumber = -1 }));
        await Invalid("SearchType", () => admins.GetBawuUserLogsAsync(Forum, new() { SearchType = (BawuSearchType)2 }));
        await Invalid("SearchType", () => admins.GetBawuPostLogsAsync(Forum, new() { SearchType = (BawuSearchType)2 }));
        await Invalid("OperationType", () => admins.GetBawuUserLogsAsync(Forum, new() { OperationType = -1 }));
        await Invalid("OperationType", () => admins.GetBawuPostLogsAsync(Forum, new() { OperationType = -1 }));
        await Invalid("endTime", () => admins.GetBawuUserLogsAsync(Forum, new() { StartTime = End, EndTime = Start }));
        await Invalid("endTime", () => admins.GetBawuPostLogsAsync(Forum, new() { StartTime = End, EndTime = Start }));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.GetBawuUserLogsAsync(Forum));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.GetBawuPostLogsAsync(Forum));
        transport.AssertComplete();

        static async Task Invalid(string parameter, Func<Task> call)
        {
            var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(call);
            Assert.AreEqual(parameter, error.ParamName);
        }
    }

    private static NameValueCollection ReadQuery(HttpRequestMessage request)
    {
        Assert.AreEqual(HttpMethod.Get, request.Method);
        Assert.AreEqual("https", request.RequestUri!.Scheme);
        var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
        Assert.AreEqual(Forum, query["word"]);
        Assert.AreEqual("utf-8", query["ie"]);
        return query;
    }

    private static void AssertFilter(NameValueCollection query, string field)
    {
        Assert.AreEqual("4", query["pn"]);
        Assert.AreEqual(Search, query["svalue"]);
        Assert.AreEqual(field, query["stype"]);
        Assert.AreEqual("7", query["op_type"]);
        Assert.AreEqual("1704067200", query["begin"]);
        Assert.AreEqual("1704067500", query["end"]);
    }
}
