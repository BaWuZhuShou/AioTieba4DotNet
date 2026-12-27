#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Users;

[TestClass]
public sealed class SelfProfileTests
{
    private const string NicknamePath = "/c/s/initNickname";
    private const string MoIndexPath = "/mo/q/newmoindex";

    [TestMethod]
    public void MergePreservesWhitespaceAndSourcePrecedence()
    {
        var initNickname = new UserInfo
        {
            UserName = " ", NickNameOld = "old", TiebaUid = 8, UserId = 1, NickNameNew = "unused",
            Portrait = "first", Gender = Gender.Male, PostNum = 2, FanNum = 3, FollowNum = 4, ForumNum = 5,
            Sign = "first"
        };
        var moIndex = new UserInfo
        {
            UserId = 9, UserName = "fallback", NickNameNew = "new", NickNameOld = "unused", TiebaUid = 7,
            Portrait = "second", Gender = Gender.Female, PostNum = 10, FanNum = 11, FollowNum = 12, ForumNum = 13,
            Sign = "second", IsVip = true
        };

        var result = SelfProfile.Merge(initNickname, moIndex);

        Assert.AreEqual(" ", result.UserName);
        Assert.AreEqual("old", result.NickNameOld);
        Assert.AreEqual("new", result.NickNameNew);
        Assert.AreEqual(9L, result.UserId);
        Assert.AreEqual(8L, result.TiebaUid);
        Assert.AreEqual("second", result.Portrait);
        Assert.AreEqual(Gender.Female, result.Gender);
        Assert.AreEqual(10, result.PostNum);
        Assert.AreEqual(11, result.FanNum);
        Assert.AreEqual(12, result.FollowNum);
        Assert.AreEqual(13, result.ForumNum);
        Assert.AreEqual("second", result.Sign);
        Assert.IsTrue(result.IsVip);
    }

    [TestMethod]
    public void MergeFallsBackForEmptyUserNameOnly()
    {
        var result = SelfProfile.Merge(new UserInfo { UserName = "" },
            new UserInfo { UserName = "fallback", NickNameOld = "unused", TiebaUid = 6 });

        Assert.AreEqual("fallback", result.UserName);
        Assert.AreEqual("", result.NickNameOld);
        Assert.AreEqual(0L, result.TiebaUid);
    }

    [TestMethod]
    public void MergeLeavesUnrelatedFieldsAtModelDefaults()
    {
        var source = new UserInfo
        {
            GLevel = 2, Age = 3, AgreeNum = 4, Ip = "unused", Icons = ["unused"], IsGod = true, IsBlocked = true,
            PrivLike = PrivLike.Hide, PrivReply = PrivReply.Fans, Uk = 5, BdUk = "unused"
        };

        var result = SelfProfile.Merge(source, source);

        Assert.AreEqual(0, result.GLevel);
        Assert.AreEqual(0f, result.Age);
        Assert.AreEqual(0, result.AgreeNum);
        Assert.AreEqual("", result.Ip);
        Assert.IsEmpty(result.Icons);
        Assert.IsFalse(result.IsGod);
        Assert.IsFalse(result.IsBlocked);
        Assert.AreEqual(PrivLike.Public, result.PrivLike);
        Assert.AreEqual(PrivReply.All, result.PrivReply);
        Assert.AreEqual(0L, result.Uk);
        Assert.AreEqual("", result.BdUk);
    }

    [TestMethod]
    [DataRow(" ", " ")]
    [DataRow("", "fallback")]
    public async Task SelfInfoReadsNicknameBeforeMoIndex(string name, string expected)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(NicknamePath, $$$"""
            {"error_code":0,"user_info":{"user_name":"{{{name}}}","name_show":"old","tieba_uid":8}}
            """);
        transport.ExpectJson(MoIndexPath, """
            {"no":0,"data":{"id":9,"name":"fallback","name_show":"unused","portrait":"fixture",
            "user_sex":2,"post_num":10,"fans_num":11,"concern_num":12,"like_forum_num":13,
            "intro":"bio","vipInfo":{"v_status":3}}}
            """, fields => Assert.AreEqual("1", fields["need_user"]));

        var result = await client.Users.GetSelfInfoAsync();

        Assert.AreEqual(expected, result.UserName);
        Assert.AreEqual("old", result.NickNameOld);
        Assert.AreEqual("", result.NickNameNew);
        Assert.AreEqual(8L, result.TiebaUid);
        Assert.AreEqual(9L, result.UserId);
        Assert.AreEqual("fixture", result.Portrait);
        Assert.IsTrue(result.IsVip);
        transport.AssertComplete(NicknamePath, MoIndexPath);
    }

    [TestMethod]
    public async Task NicknameFailureStopsBeforeMoIndex()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(NicknamePath, """{"error_code":403,"error_msg":"denied"}""");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Users.GetSelfInfoAsync());

        Assert.AreEqual(403, error.Code);
        transport.AssertComplete(NicknamePath);
    }

    [TestMethod]
    public async Task CancellationDuringNicknameStopsBeforeMoIndex()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        using var cancellation = new CancellationTokenSource();
        transport.Expect(NicknamePath, (_, _) =>
        {
            cancellation.Cancel();
            return Task.FromResult(ForumLookupTestTransport.JsonResponse("""{"error_code":0,"user_info":{}}"""));
        });

        var pending = client.Users.GetSelfInfoAsync(cancellation.Token);
        await Assert.ThrowsAsync<OperationCanceledException>(() => pending);

        Assert.IsTrue(pending.IsCanceled);
        transport.AssertComplete(NicknamePath);
    }

    [TestMethod]
    public async Task GuestCannotStartEitherProfileRequest()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();

        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => client.Users.GetSelfInfoAsync());
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => client.Users.GetSelfInfoMoIndexAsync());

        transport.AssertComplete();
    }
}
