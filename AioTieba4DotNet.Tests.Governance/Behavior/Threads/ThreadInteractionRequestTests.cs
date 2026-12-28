#nullable enable
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;
using static AioTieba4DotNet.Tests.Governance.Support.TransportFixtures;
using AgreeApi = AioTieba4DotNet.Api.Agree.Agree;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

[TestClass]
public sealed class ThreadInteractionRequestTests
{
    private const string AgreePath = "/c/c/agree/opAgree";

    [TestMethod]
    [DataRow(0L, true, "0", "3")]
    [DataRow(202L, false, "202", "1")]
    [DataRow(303L, true, "303", "2")]
    public async Task AgreeDistinguishesCommentAndThread(long pid, bool comment, string postId, string objectType)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        // 每个目标从同一入口分别发赞、撤赞、踩、撤踩，pid 为零时主题优先。
        await CheckAsync(false, false, "2", "0");
        await CheckAsync(false, true, "2", "1");
        await CheckAsync(true, false, "5", "0");
        await CheckAsync(true, true, "5", "1");
        transport.AssertComplete(LoginPath, AgreePath, AgreePath, AgreePath, AgreePath);

        async Task CheckAsync(bool disagree, bool undo, string agreeType, string operation)
        {
            transport.ExpectJson(AgreePath, SuccessBody, fields =>
            {
                Assert.AreEqual(ValidBduss, fields["BDUSS"]);
                Assert.AreEqual("fixture-tbs", fields["tbs"]);
                Assert.IsFalse(string.IsNullOrWhiteSpace(fields["cuid"]));
                Assert.AreEqual("12.64.1.1", fields["_client_version"]);
                Assert.AreEqual("101", fields["thread_id"]);
                Assert.AreEqual(postId, fields["post_id"]);
                Assert.AreEqual(objectType, fields["obj_type"]);
                Assert.DoesNotContain("content_type", fields.Keys);
                Assert.AreEqual(agreeType, fields["agree_type"]);
                Assert.AreEqual(operation, fields["op_type"]);
            });
            Assert.IsTrue(await client.Threads.AgreeAsync(101, pid, comment, disagree, undo));
        }
    }

    [TestMethod]
    public async Task RejectedUndoDisagreeKeepsServerErrorAndSendsOnce()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(AgreePath, """{"error_code":403,"error_msg":"拒绝撤销"}""", commentForm =>
        {
            Assert.AreEqual("2", commentForm["obj_type"]);
            Assert.AreEqual("5", commentForm["agree_type"]);
            Assert.AreEqual("1", commentForm["op_type"]);
            Assert.AreEqual("303", commentForm["post_id"]);
        });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Threads.DisagreeAsync(101, 303, isComment: true, isUndo: true));

        Assert.AreEqual(403, error.Code);
        Assert.Contains("拒绝撤销", error.Message);
        transport.AssertComplete(LoginPath, AgreePath);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RawAgreeSendsEmptyFieldsWhenAccountOrTbsIsAbsent(bool withAccount)
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("agree"));
        if (withAccount)
            http.SetAccount(new SessionAccount(ValidBduss) { CuidGalaxy2 = "fixture-galaxy" });
        transport.ExpectJson(AgreePath, SuccessBody, fields =>
        {
            Assert.AreEqual(withAccount ? ValidBduss : "", fields["BDUSS"]);
            Assert.AreEqual(withAccount ? "fixture-galaxy" : "", fields["cuid"]);
            Assert.AreEqual("", fields["tbs"]);
            Assert.AreEqual("3", fields["obj_type"]);
        });

        Assert.IsTrue(await new AgreeApi(http).RequestAsync(101, 0, false, false, false));

        transport.AssertComplete(AgreePath);
    }

    [TestMethod]
    public async Task MissingAuthenticationStopsBeforeLookupOrWrite()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();

        var post = await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => client.Threads.AddPostAsync(ForumName, ThreadId, "离线回复"));
        var agree = await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => client.Threads.AgreeAsync(ThreadId));

        Assert.Contains("AddPostAsync", post.Message);
        Assert.Contains("AgreeAsync", agree.Message);
        transport.AssertComplete();
    }
}
