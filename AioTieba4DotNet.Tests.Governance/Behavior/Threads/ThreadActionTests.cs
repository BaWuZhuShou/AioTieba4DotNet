#nullable enable
using System;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

[TestClass]
public sealed class ThreadActionTests
{
    [TestMethod]
    public Task AgreeOnThreadKeepsWireFlags() =>
        AssertActionAsync(threads => threads.AgreeAsync(101), "0", "2", "0", "3");

    [TestMethod]
    public Task DisagreeOnPostKeepsWireFlags() =>
        AssertActionAsync(threads => threads.DisagreeAsync(101, 202), "202", "5", "0", "1");

    [TestMethod]
    public Task UndoAgreeOnPostKeepsWireFlags() =>
        AssertActionAsync(threads => threads.UnagreeAsync(101, 202), "202", "2", "1", "1");

    [TestMethod]
    public Task UndoDisagreeOnCommentKeepsWireFlags() =>
        AssertActionAsync(threads => threads.UndisagreeAsync(101, 303, isComment: true), "303", "5", "1", "2");

    private static async Task AssertActionAsync(Func<IThreadModule, Task<bool>> act,
        string postId, string agreeType, string opType, string objType)
    {
        const string path = "/c/c/agree/opAgree";
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(path, SuccessBody, fields =>
        {
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual("101", fields["thread_id"]);
            Assert.AreEqual(postId, fields["post_id"]);
            Assert.AreEqual(agreeType, fields["agree_type"]);
            Assert.AreEqual(opType, fields["op_type"]);
            Assert.AreEqual(objType, fields["obj_type"]);
        });

        Assert.IsTrue(await act(client.Threads));
        transport.AssertComplete(LoginPath, path);
    }

    [TestMethod]
    public async Task RecoveryPageSizeLimitRemainsFifty()
    {
        const string path = "/mo/q/manage/getRecoverList";
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => client.Threads.GetRecoversAsync("sample", rn: 51));
        Assert.AreEqual("rn", error.ParamName);
        Assert.AreEqual(51, Assert.IsInstanceOfType<int>(error.ActualValue));
        transport.AssertComplete();

        transport.ExpectFid("sample", 101);
        transport.ExpectJson(path, """{"no":0,"data":{"thread_list":[]}}""", fields =>
        {
            Assert.AreEqual("101", fields["forum_id"]);
            Assert.AreEqual("50", fields["rn"]);
        });

        var result = await client.Threads.GetRecoversAsync("sample", rn: 50);
        Assert.IsEmpty(result.Objs);
        transport.AssertComplete(FidPath, path);
    }
}
