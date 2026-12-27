#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

[TestClass]
public sealed class ForumQueryValidationTests
{
    [TestMethod]
    public async Task ZeroIdFailsBeforeAuthenticationOrLevelBootstrap()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;

        Task[] queries =
        [
            forums.GetRecomStatusAsync(0), forums.GetStatisticsAsync(0),
            forums.GetForumLevelAsync(0), forums.GetRoomListByFidAsync(0)
        ];
        foreach (var query in queries)
        {
            var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => query);
            Assert.AreEqual("fid", error.ParamName);
            Assert.AreEqual(0UL, error.ActualValue);
        }

        transport.AssertComplete();
    }

    [TestMethod]
    public async Task RequiredTextFollowsForumNameAndPrecedesPagination()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;

        var name = await Assert.ThrowsExactlyAsync<ArgumentException>(() => forums.SearchExactAsync(" ", "", 0));
        Assert.AreEqual("fname", name.ParamName);
        var search = await Assert.ThrowsExactlyAsync<ArgumentException>(() => forums.SearchExactAsync("sample", " ", 0));
        Assert.AreEqual("query", search.ParamName);
        var square = await Assert.ThrowsExactlyAsync<ArgumentException>(() => forums.GetSquareForumsAsync("", 0));
        Assert.AreEqual("cname", square.ParamName);

        var page = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            forums.SearchExactAsync("sample", "term", 0));
        Assert.AreEqual("pn", page.ParamName);
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => forums.GetSquareForumsAsync("sample"));
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task CancellationPrecedesIdAndTextValidation()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;
        var token = new CancellationToken(true);

        Task[] queries =
        [
            forums.GetRecomStatusAsync(0, token), forums.GetStatisticsAsync(0, token),
            forums.GetForumLevelAsync(0, token), forums.GetRoomListByFidAsync(0, token),
            forums.SearchExactAsync("sample", "", cancellationToken: token),
            forums.GetSquareForumsAsync("", cancellationToken: token)
        ];
        foreach (var query in queries)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => query);
            Assert.AreEqual(token, error.CancellationToken);
        }

        transport.AssertComplete();
    }
}
