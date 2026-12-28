#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Api.AddBlacklistOld;
using AioTieba4DotNet.Api.DelBlacklistOld;
using AioTieba4DotNet.Api.FollowUser;
using AioTieba4DotNet.Api.GetBlacklist;
using AioTieba4DotNet.Api.GetFans;
using AioTieba4DotNet.Api.RemoveFan;
using AioTieba4DotNet.Api.UnfollowUser;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Transport.Http;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Users;

[TestClass]
public sealed class UserRelationsRequestTests
{
    private const string FollowPath = "/c/c/user/follow";
    private const string UnfollowPath = "/c/c/user/unfollow";
    private const string RemoveFanPath = "/c/c/user/removeFans";
    private const string FollowsPath = "/c/u/follow/followList";
    private const string AddPath = "/c/c/user/userMuteAdd";
    private const string RemovePath = "/c/c/user/userMuteDel";
    private const string SetPath = "/c/c/user/setUserBlack";

    [TestMethod]
    [DataRow("{}", 0, 0, false)]
    [DataRow("""{"follow_list":null,"pn":3,"total_follow_num":41,"has_more":2}""", 3, 41, true)]
    public async Task MissingOrNullFollowsKeepResponsePagination(string body, int page, int total, bool hasPrevious)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(FollowsPath, body, form =>
        {
            Assert.AreEqual(ValidBduss, form["BDUSS"]);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
            Assert.AreEqual("5000000001", form["uid"]);
            Assert.AreEqual("1", form["pn"]);
        });

        var result = await client.Users.GetFollowsAsync(5000000001L);

        Assert.IsEmpty(result);
        Assert.AreEqual(page, result.Page.CurrentPage);
        Assert.AreEqual(total, result.Page.TotalCount);
        Assert.AreEqual(hasPrevious, result.Page.HasPrevious);
        Assert.IsFalse(result.Page.HasMore);
        transport.AssertComplete(FollowsPath);
    }

    [TestMethod]
    [DataRow("""{"pn":null}""")]
    [DataRow("""{"total_follow_num":null}""")]
    [DataRow("""{"has_more":null}""")]
    public async Task ExplicitNullFollowNumbersCannotUseMissingFieldDefaults(string body)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectJson(FollowsPath, body);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => client.Users.GetFollowsAsync(41));

        transport.AssertComplete(FollowsPath);
    }

    [TestMethod]
    public async Task RawListsWithoutAccountSendEmptyBdussAndKeepPageWhenUsersAreMissing()
    {
        const string fansPath = "/c/u/fans/page";
        const string blacklistPath = "/c/u/user/userBlackPage";
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("offline"));
        transport.ExpectJson(fansPath, """{"page":{"current_page":4,"total_count":52}}""", form =>
        {
            Assert.AreEqual("", form["BDUSS"]);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
            Assert.AreEqual("37", form["uid"]);
            Assert.AreEqual("3", form["pn"]);
        });
        transport.ExpectJson(blacklistPath, "{}", form =>
        {
            Assert.AreEqual("", form["BDUSS"]);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
        });

        var fans = await new GetFans(http).RequestAsync(37, 3);
        var blacklist = await new GetBlacklist(http).RequestAsync();

        Assert.IsEmpty(fans);
        Assert.AreEqual(4, fans.Page.CurrentPage);
        Assert.AreEqual(52, fans.Page.TotalCount);
        Assert.IsEmpty(blacklist);
        transport.AssertComplete(fansPath, blacklistPath);
    }

    [TestMethod]
    public async Task RawSocialWritesWithoutAccountKeepTargetAndSendEmptyCredentials()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("offline"));
        transport.ExpectJson(FollowPath, SuccessBody, form => CheckTarget(form, "portrait", "tb.a"));
        transport.ExpectJson(UnfollowPath, SuccessBody, form => CheckTarget(form, "portrait", "tb.b"));
        transport.ExpectJson(RemoveFanPath, SuccessBody, form => CheckTarget(form, "fans_uid", "5000000001"));

        Assert.IsTrue(await new FollowUser(http).RequestAsync("tb.a"));
        Assert.IsTrue(await new UnfollowUser(http).RequestAsync("tb.b"));
        Assert.IsTrue(await new RemoveFan(http).RequestAsync(5000000001L));

        transport.AssertComplete(FollowPath, UnfollowPath, RemoveFanPath);

        static void CheckTarget(Dictionary<string, string> form, string field, string value)
        {
            Assert.AreEqual("", form["BDUSS"]);
            Assert.AreEqual("", form["tbs"]);
            Assert.AreEqual(value, form[field]);
        }
    }

    [TestMethod]
    [DataRow(FollowPath, "portrait", "tb.a")]
    [DataRow(UnfollowPath, "portrait", "tb.b")]
    [DataRow(RemoveFanPath, "fans_uid", "5000000001")]
    public async Task RejectedSocialWriteKeepsLoginTbsAndIsNotResent(string path, string field, string target)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(path, """{"error_code":43,"error_msg":"denied","anti":{"tbs":"ignored"}}""", form =>
        {
            Assert.AreEqual(ValidBduss, form["BDUSS"]);
            Assert.AreEqual("fixture-tbs", form["tbs"]);
            Assert.AreEqual(target, form[field]);
        });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => path switch
        {
            FollowPath => client.Users.FollowAsync("tb.a"),
            UnfollowPath => client.Users.UnfollowAsync("tb.b"),
            RemoveFanPath => client.Users.RemoveFanAsync(5000000001L),
            _ => throw new ArgumentOutOfRangeException(nameof(path))
        });

        Assert.AreEqual(43, error.Code);
        Assert.Contains("denied", error.Message);
        Assert.AreEqual("fixture-tbs", await client.Users.GetTbsAsync());
        transport.AssertComplete(LoginPath, path);
    }

    [TestMethod]
    public async Task CancelingAnInFlightFollowDoesNotResendOrDiscardTheLoginTbs()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        using var cancellation = new CancellationTokenSource();
        transport.ExpectJson(LoginPath, LoginBody);
        transport.Expect(FollowPath, (_, ct) =>
        {
            cancellation.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(JsonResponse(SuccessBody));
        });

        var pending = client.Users.FollowAsync("tb.a", cancellation.Token);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => pending);

        Assert.IsTrue(pending.IsCanceled);
        Assert.AreEqual(cancellation.Token, error.CancellationToken);
        Assert.AreEqual("fixture-tbs", await client.Users.GetTbsAsync());
        transport.AssertComplete(LoginPath, FollowPath);
    }

    [TestMethod]
    public async Task RawLegacyWritesAcceptMissingCodesAndOmitTbsWithoutAnAccount()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("offline"));
        transport.ExpectJson(AddPath, "{}", form => CheckMute(form, "31"));
        transport.ExpectJson(RemovePath, "{}", form => CheckMute(form, "32"));

        Assert.IsTrue(await new AddBlacklistOld(http).RequestAsync(31));
        Assert.IsTrue(await new DelBlacklistOld(http).RequestAsync(32));

        transport.AssertComplete(AddPath, RemovePath);

        static void CheckMute(Dictionary<string, string> form, string userId)
        {
            Assert.AreEqual("", form["BDUSS"]);
            Assert.AreEqual(userId, form["mute_user"]);
            Assert.IsFalse(form.ContainsKey("tbs"));
        }
    }

    [TestMethod]
    [DataRow("""{"error_code":41,"error_msg":"primary","errorno":42,"errmsg":"secondary"}""", 41, "primary")]
    [DataRow("""{"error_code":0,"error_msg":"ignored","errorno":42,"errmsg":"secondary"}""", 42, "secondary")]
    public async Task BothLegacyWritesPreferErrorCodeAndSendOnce(string body, int code, string message)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(AddPath, body, CheckTarget);
        transport.ExpectJson(RemovePath, body, CheckTarget);

        var add = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Users.AddBlacklistOldAsync(5000000001L));
        var remove = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Users.RemoveBlacklistOldAsync(5000000001L));

        Assert.AreEqual(code, add.Code);
        Assert.Contains(message, add.Message);
        Assert.AreEqual(code, remove.Code);
        Assert.Contains(message, remove.Message);
        transport.AssertComplete(AddPath, RemovePath);

        static void CheckTarget(Dictionary<string, string> form)
        {
            Assert.AreEqual(ValidBduss, form["BDUSS"]);
            Assert.AreEqual("5000000001", form["mute_user"]);
            Assert.IsFalse(form.ContainsKey("tbs"));
        }
    }

    [TestMethod]
    [DataRow(BlacklistType.All, 1, 1, 1)]
    [DataRow(BlacklistType.None, 2, 2, 2)]
    [DataRow(BlacklistType.Follow, 1, 2, 2)]
    [DataRow(BlacklistType.Interact, 2, 1, 2)]
    [DataRow(BlacklistType.Chat, 2, 2, 1)]
    public async Task BlacklistDefaultsToAllAndSetsEachPermissionIndependently(BlacklistType type, int follow,
        int interact, int chat)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.Expect(SetPath, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("https", request.RequestUri!.Scheme);
            Assert.AreEqual("?cmd=309697", request.RequestUri.Query);
            var bytes = await MultipartProtobuf.ReadAsync(request, ct);
            var data = SetUserBlackReqIdl.Parser.ParseFrom(bytes).Data;
            Assert.AreEqual(5000000001L, data.BlackUid);
            Assert.AreEqual(ValidBduss, data.Common.BDUSS);
            Assert.AreEqual("12.64.1.1", data.Common.ClientVersion);
            Assert.AreEqual(2, data.Common.ClientType);
            Assert.AreEqual(follow, data.PermList.Follow);
            Assert.AreEqual(interact, data.PermList.Interact);
            Assert.AreEqual(chat, data.PermList.Chat);
            return BlacklistResponse(new Error());
        });

        var success = type == BlacklistType.All
            ? await client.Users.SetBlacklistAsync(5000000001L)
            : await client.Users.SetBlacklistAsync(5000000001L, type);

        Assert.IsTrue(success);
        transport.AssertComplete(SetPath);
    }

    [TestMethod]
    public async Task RejectedPermissionUpdateDoesNotRetryOrSwitchToLegacyWrites()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.Expect(SetPath, (_, _) =>
            Task.FromResult(BlacklistResponse(new Error { Errorno = 53, Errmsg = "denied" })));

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Users.SetBlacklistAsync(41, BlacklistType.None));

        Assert.AreEqual(53, error.Code);
        Assert.Contains("denied", error.Message);
        transport.AssertComplete(SetPath);
    }

    private static HttpResponseMessage BlacklistResponse(Error error) => new()
    {
        Content = new ByteArrayContent(new SetUserBlackResIdl { Error = error }.ToByteArray())
    };
}
