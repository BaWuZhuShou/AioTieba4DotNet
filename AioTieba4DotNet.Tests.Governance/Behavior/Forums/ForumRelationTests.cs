#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

[TestClass]
public sealed class ForumRelationTests
{
    private const string FollowPath = "/c/c/forum/like";
    private const string UnfollowPath = "/c/c/forum/unfavolike";
    private const string DislikePath = "/c/c/excellent/submitDislike";
    private const string UndislikePath = "/c/c/excellent/submitCancelDislike";

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task FollowPreparesTbsBeforeAnyLookupAndWritesResolvedId(bool byName)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        if (byName)
            transport.ExpectFid("sample", 101);
        ExpectFollowWrite(transport, FollowPath);

        var result = byName ? await client.Forums.FollowAsync("sample") : await client.Forums.FollowAsync(101);

        Assert.IsTrue(result);
        transport.AssertComplete(byName ? [LoginPath, FidPath, FollowPath] : [LoginPath, FollowPath]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task UnfollowPreparesTbsBeforeAnyLookupAndWritesResolvedId(bool byName)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        if (byName)
            transport.ExpectFid("sample", 101);
        ExpectFollowWrite(transport, UnfollowPath);

        var result = byName ? await client.Forums.UnfollowAsync("sample") : await client.Forums.UnfollowAsync(101);

        Assert.IsTrue(result);
        transport.AssertComplete(byName ? [LoginPath, FidPath, UnfollowPath] : [LoginPath, UnfollowPath]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task DislikeWritesResolvedIdWithoutTbs(bool byName)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        if (byName)
            transport.ExpectFid("sample", 101);
        transport.ExpectJson(DislikePath, SuccessBody, fields =>
        {
            Assert.AreEqual(101UL, JArray.Parse(fields["dislike"])[0].Value<ulong>("fid"));
            Assert.AreEqual("homepage", fields["dislike_from"]);
        });

        var result = byName ? await client.Forums.DislikeAsync("sample") : await client.Forums.DislikeAsync(101);

        Assert.IsTrue(result);
        transport.AssertComplete(byName ? [FidPath, DislikePath] : [DislikePath]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task UndislikeWritesResolvedIdWithoutTbs(bool byName)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        if (byName)
            transport.ExpectFid("sample", 101);
        transport.ExpectJson(UndislikePath, SuccessBody, fields => Assert.AreEqual("101", fields["forum_id"]));

        var result = byName ? await client.Forums.UndislikeAsync("sample") : await client.Forums.UndislikeAsync(101);

        Assert.IsTrue(result);
        transport.AssertComplete(byName ? [FidPath, UndislikePath] : [UndislikePath]);
    }

    [TestMethod]
    public async Task RelationsReuseIdentityAcrossQueriesAndKeepSuccessfulLookupAfterWriteFailure()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid("sample", 101);
        transport.ExpectJson(FollowPath, """{"error_code":0,"error":{"errno":42,"errmsg":"denied"}}""");
        ExpectFollowWrite(transport, UnfollowPath);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Forums.FollowAsync("sample"));

        Assert.AreEqual(42, error.Code);
        Assert.AreEqual("sample", await client.Forums.GetFnameAsync(101));
        Assert.IsTrue(await client.Forums.UnfollowAsync("sample"));
        transport.AssertComplete(LoginPath, FidPath, FollowPath, UnfollowPath);
    }

    [TestMethod]
    public async Task MissingAccountRejectsEveryOverloadBeforeLookupOrWrite()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;

        Task[] operations =
        [
            forums.FollowAsync("sample"), forums.FollowAsync(101),
            forums.UnfollowAsync("sample"), forums.UnfollowAsync(101),
            forums.DislikeAsync("sample"), forums.DislikeAsync(101),
            forums.UndislikeAsync("sample"), forums.UndislikeAsync(101)
        ];
        foreach (var operation in operations)
            await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => operation);

        transport.AssertComplete();
    }

    [TestMethod]
    public async Task ZeroIdFaultsBeforeAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;

        Task[] operations =
        [
            forums.FollowAsync(0), forums.UnfollowAsync(0), forums.DislikeAsync(0), forums.UndislikeAsync(0)
        ];
        foreach (var operation in operations)
        {
            var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => operation);
            Assert.AreEqual("fid", error.ParamName);
        }

        transport.AssertComplete();
    }

    [TestMethod]
    public async Task CancellationPrecedesAuthenticationAndIdValidation()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;
        var token = new CancellationToken(true);

        Task[] operations =
        [
            forums.FollowAsync("sample", token), forums.FollowAsync(0, token),
            forums.UnfollowAsync("sample", token), forums.UnfollowAsync(0, token),
            forums.DislikeAsync("sample", token), forums.DislikeAsync(0, token),
            forums.UndislikeAsync("sample", token), forums.UndislikeAsync(0, token)
        ];
        foreach (var operation in operations)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => operation);
            Assert.AreEqual(token, error.CancellationToken);
        }

        transport.AssertComplete();
    }

    private static void ExpectFollowWrite(ForumLookupTestTransport transport, string path)
    {
        transport.ExpectJson(path, SuccessBody, fields =>
        {
            Assert.AreEqual("101", fields["fid"]);
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
        });
    }
}
