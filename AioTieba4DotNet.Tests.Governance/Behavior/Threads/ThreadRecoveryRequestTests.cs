#nullable enable
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using AioTieba4DotNet.Api.GetRecovers;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

[TestClass]
public sealed class ThreadRecoveryRequestTests
{
    private const string InfoPath = "/mo/q/bawu/getRecoverInfo";
    private const string ListPath = "/mo/q/manage/getRecoverList";
    private const string RecoverPath = "/mo/q/bawurecoverthread";
    private const string Denied = """{"no":403,"error":"拒绝恢复","error_code":401,"error_msg":"其他错误"}""";

    [TestMethod]
    public async Task RecoveryChoosesPostOrThreadSubtype()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid("合成吧", 101);
        transport.Expect(InfoPath, (request, _) =>
        {
            var postQuery = HttpUtility.ParseQueryString(WebQuery(request));
            Assert.AreEqual("101", postQuery["forum_id"]);
            Assert.AreEqual("202", postQuery["thread_id"]);
            Assert.AreEqual("303", postQuery["post_id"]);
            Assert.AreEqual("1", postQuery["type"]);
            Assert.AreEqual("2", postQuery["sub_type"]);
            return Task.FromResult(JsonResponse("""
                {"no":0,"data":{"thread_info":{"thread_id":202,"post_id":303,
                  "content_detail":[{"type":1,"value":"楼层正文"}]},"user_info":{"show_nickname":"楼层作者"}}}
                """));
        });
        transport.Expect(InfoPath, (request, _) =>
        {
            var threadQuery = HttpUtility.ParseQueryString(WebQuery(request));
            Assert.AreEqual("404", threadQuery["forum_id"]);
            Assert.AreEqual("505", threadQuery["thread_id"]);
            Assert.AreEqual("0", threadQuery["post_id"]);
            Assert.AreEqual("1", threadQuery["type"]);
            Assert.AreEqual("1", threadQuery["sub_type"]);
            return Task.FromResult(JsonResponse("""
                {"no":0,"data":{"thread_info":{"thread_id":505,"post_id":0,"title":"主题",
                  "content_detail":[{"type":1,"value":"正文"}]},"user_info":{"user_name":"楼主"}}}
                """));
        });

        var post = await client.Threads.GetRecoverInfoAsync("合成吧", 202, 303);
        var thread = await client.Threads.GetRecoverInfoAsync(404UL, 505);

        Assert.AreEqual(202L, post.Tid);
        Assert.AreEqual(303L, post.Pid);
        Assert.AreEqual("楼层正文", post.Text);
        Assert.AreEqual("楼层作者", post.User.ShowName);
        Assert.AreEqual(505L, thread.Tid);
        Assert.AreEqual(0L, thread.Pid);
        Assert.AreEqual("主题\n正文", thread.Text);
        Assert.AreEqual("楼主", thread.User.ShowName);
        transport.AssertComplete(FidPath, InfoPath, InfoPath);
    }

    [TestMethod]
    public async Task RecoveryListPreservesPaginationAndAppendsOnlyRequestedUser()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid("合成吧", 101);
        transport.Expect(ListPath, (request, _) =>
        {
            Assert.AreEqual("?rn=12&forum_id=101&pn=3&type=1&sub_type=1&uid=9876543210", WebQuery(request));
            return Task.FromResult(JsonResponse("""
                {"no":0,"data":{"page":{"pn":3,"rn":12,"has_more":1},"thread_list":[
                  {"thread_info":{"tid":202,"abstract":"主题摘要"},"post_info":{"pid":303,"abstract":"回复摘要"},
                   "is_foor":1,"is_frs_mask":0}]}}
                """));
        });
        transport.Expect(ListPath, (request, _) =>
        {
            Assert.AreEqual("?rn=10&forum_id=404&pn=1&type=1&sub_type=1", WebQuery(request));
            return Task.FromResult(JsonResponse("""{"no":0,"data":{"thread_list":[]}}"""));
        });

        var filtered = await client.Threads.GetRecoversAsync("合成吧", 3, 12, 9876543210L);
        var all = await client.Threads.GetRecoversAsync(404UL);

        Assert.AreEqual(3, filtered.Page.CurrentPage);
        Assert.AreEqual(12, filtered.Page.PageSize);
        Assert.IsTrue(filtered.Page.HasPrevious);
        Assert.IsTrue(filtered.HasMore);
        Assert.HasCount(1, filtered);
        Assert.AreEqual(202L, filtered[0].Tid);
        Assert.AreEqual(303L, filtered[0].Pid);
        Assert.AreEqual("回复摘要", filtered[0].Text);
        Assert.IsTrue(filtered[0].IsFloor);
        Assert.IsFalse(filtered[0].IsHide);
        Assert.IsEmpty(all);
        Assert.IsFalse(all.HasMore);
        transport.AssertComplete(FidPath, ListPath, ListPath);
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(-1L)]
    public async Task RawListOmitsNonPositiveUserId(long userId)
    {
        // 模块会先拒绝非正 uid，直接检查请求层自己的省略规则。
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("recovers"));
        transport.Expect(ListPath, (request, _) =>
        {
            Assert.AreEqual("?rn=11&forum_id=101&pn=2&type=1&sub_type=1", WebQuery(request));
            return Task.FromResult(JsonResponse("""{"no":0,"data":{"thread_list":[]}}"""));
        });

        Assert.IsEmpty(await new GetRecovers(http).RequestAsync(101, userId, 2, 11));
        transport.AssertComplete(ListPath);
    }

    [TestMethod]
    [DataRow(202L, 0L, false, "0", "0")]
    [DataRow(0L, 303L, false, "1", "0")]
    [DataRow(202L, 0L, true, "0", "1")]
    [DataRow(0L, 303L, true, "1", "1")]
    public async Task RecoverPostsOneWebFormWithIndependentTargetAndMask(long tid, long pid, bool hide,
        string type, string mask)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid("合成吧", 101);
        transport.Expect(RecoverPath, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("https://tieba.baidu.com/mo/q/bawurecoverthread", request.RequestUri!.AbsoluteUri);
            Assert.AreEqual("application/x-www-form-urlencoded", request.Content!.Headers.ContentType!.MediaType);
            var body = await request.Content.ReadAsStringAsync(ct);
            Assert.AreEqual($"tbs=fixture-tbs&fn=-&fid=101&tid_list%5B%5D={tid}&pid_list%5B%5D={pid}" +
                $"&type_list%5B%5D={type}&is_frs_mask_list%5B%5D={mask}", body);
            return JsonResponse("""{"no":0,"error_code":401}""");
        });

        Assert.IsTrue(await client.Threads.RecoverAsync("合成吧", tid, pid, hide));
        transport.AssertComplete(LoginPath, FidPath, RecoverPath);
    }

    [TestMethod]
    public async Task WebQueriesAndWritePreserveWebDenialWithoutReplay()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(ListPath, Denied);
        transport.ExpectJson(InfoPath, Denied);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid("合成吧", 101);
        transport.ExpectJson(RecoverPath, Denied);

        await AssertDeniedAsync(() => client.Threads.GetRecoversAsync(101UL));
        await AssertDeniedAsync(() => client.Threads.GetRecoverInfoAsync(101UL, 202));
        await AssertDeniedAsync(() => client.Threads.RecoverAsync("合成吧", pid: 303));

        transport.AssertComplete(ListPath, InfoPath, LoginPath, FidPath, RecoverPath);

        static async Task AssertDeniedAsync(Func<Task> operation)
        {
            var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(operation);
            Assert.AreEqual(403, error.Code);
            Assert.Contains("拒绝恢复", error.Message);
        }
    }

    [TestMethod]
    public async Task InvalidForumThenPageThenUserFailBeforeAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var threads = client.Threads;

        var name = await Assert.ThrowsExactlyAsync<ArgumentException>(() => threads.GetRecoversAsync(" ", 0));
        Assert.AreEqual("fname", name.ParamName);
        await AssertRangeAsync(threads.GetRecoversAsync(0UL, 0), "fid", 0UL);
        await AssertRangeAsync(threads.GetRecoversAsync("吧", 0, 0, 0), "pn", 0);
        await AssertRangeAsync(threads.GetRecoversAsync(101UL, 0, 0, 0), "pn", 0);
        await AssertRangeAsync(threads.GetRecoversAsync("吧", 1, 0, 0), "rn", 0);
        await AssertRangeAsync(threads.GetRecoversAsync(101UL, 1, 51, 0), "rn", 51);
        await AssertRangeAsync(threads.GetRecoversAsync("吧", userId: 0), "userId", 0L);
        await AssertRangeAsync(threads.GetRecoversAsync(101UL, userId: -1), "userId", -1L);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task RecoveryInfoRequiresForumThenPositiveThreadThenNonNegativePost()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var threads = client.Threads;

        var name = await Assert.ThrowsExactlyAsync<ArgumentException>(() => threads.GetRecoverInfoAsync(" ", 0));
        Assert.AreEqual("fname", name.ParamName);
        await AssertRangeAsync(threads.GetRecoverInfoAsync(0UL, 0), "fid", 0UL);
        await AssertRangeAsync(threads.GetRecoverInfoAsync("吧", 0, -1), "tid", 0L);
        await AssertRangeAsync(threads.GetRecoverInfoAsync(101UL, 0, 303), "tid", 0L);
        await AssertRangeAsync(threads.GetRecoverInfoAsync("吧", 202, -1), "pid", -1L);
        await AssertRangeAsync(threads.GetRecoverInfoAsync(101UL, 202, -1), "pid", -1L);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task RecoverRequiresExactlyOneTargetBeforeLogin()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => client.Threads.RecoverAsync("吧"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => client.Threads.RecoverAsync("吧", 202, 303));
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task MissingAuthenticationStopsRecoveryBeforeLookup()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var threads = client.Threads;

        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => threads.GetRecoversAsync("吧"));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => threads.GetRecoversAsync(101UL));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => threads.GetRecoverInfoAsync("吧", 202));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => threads.GetRecoverInfoAsync(101UL, 202));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => threads.RecoverAsync("吧", 202));
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task CancellationPrecedesRecoveryValidation()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var threads = client.Threads;
        var token = new CancellationToken(true);
        Task[] operations =
        [
            threads.GetRecoversAsync("", cancellationToken: token),
            threads.GetRecoversAsync(0UL, cancellationToken: token),
            threads.GetRecoverInfoAsync("", 0, cancellationToken: token),
            threads.GetRecoverInfoAsync(0UL, 0, cancellationToken: token),
            threads.RecoverAsync("", cancellationToken: token)
        ];
        foreach (var operation in operations)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => operation);
            Assert.AreEqual(token, error.CancellationToken);
        }
        transport.AssertComplete();
    }

    private static string WebQuery(HttpRequestMessage request)
    {
        Assert.AreEqual(HttpMethod.Get, request.Method);
        Assert.AreEqual("https://tieba.baidu.com", request.RequestUri!.GetLeftPart(UriPartial.Authority));
        return request.RequestUri.Query;
    }

    private static async Task AssertRangeAsync(Task operation, string parameter, object value)
    {
        var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => operation);
        Assert.AreEqual(parameter, error.ParamName);
        Assert.AreEqual(value, error.ActualValue);
    }
}
