#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Users;

[TestClass]
public sealed class UserRelationTests
{
    [TestMethod]
    [DataRow("follow", "/c/c/user/follow", "portrait", "fixture")]
    [DataRow("unfollow", "/c/c/user/unfollow", "portrait", "fixture")]
    [DataRow("removeFan", "/c/c/user/removeFans", "fans_uid", "42")]
    public async Task SocialWriteObtainsTbsBeforeSendingTarget(string action, string path, string field, string target)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(ForumLookupTestTransport.LoginPath, ForumLookupTestTransport.LoginBody);
        transport.ExpectJson(path, ForumLookupTestTransport.SuccessBody, fields =>
        {
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual(target, fields[field]);
        });

        var result = await (action switch
        {
            "follow" => client.Users.FollowAsync("fixture"),
            "unfollow" => client.Users.UnfollowAsync("fixture"),
            "removeFan" => client.Users.RemoveFanAsync(42),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        });

        Assert.IsTrue(result);
        transport.AssertComplete(ForumLookupTestTransport.LoginPath, path);
    }

    [TestMethod]
    public async Task FailedLoginPreventsFollow()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(ForumLookupTestTransport.LoginPath, """{"error_code":403,"error_msg":"denied"}""");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Users.FollowAsync("fixture"));

        Assert.AreEqual(403, error.Code);
        transport.AssertComplete(ForumLookupTestTransport.LoginPath);
    }

    [TestMethod]
    public async Task GuestCanReadFollowsWithoutLogin()
    {
        const string path = "/c/u/follow/followList";
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectJson(path, """
            {"error_code":0,"follow_list":[{"id":17,"name":"a","name_show":"A","portrait":"a"}],
             "pn":2,"total_follow_num":48,"has_more":1}
            """, fields =>
        {
            Assert.AreEqual("42", fields["uid"]);
            Assert.AreEqual("2", fields["pn"]);
        });

        var follows = await client.Users.GetFollowsAsync(42, 2);

        Assert.AreEqual(17L, follows[0].UserId);
        Assert.AreEqual(2, follows.Page.CurrentPage);
        Assert.IsTrue(follows.Page.HasMore);
        transport.AssertComplete(path);
    }

    [TestMethod]
    public async Task AuthenticatedFansReadDoesNotRequireTbs()
    {
        const string path = "/c/u/fans/page";
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(path, """
            {"error_code":0,"user_list":[{"id":21,"name":"a","name_show":"A","portrait":"a"}],
             "page":{"current_page":3,"page_size":10,"total_page":3,"total_count":21,"has_more":0,"has_prev":1}}
            """, fields =>
        {
            Assert.AreEqual("43", fields["uid"]);
            Assert.AreEqual("3", fields["pn"]);
        });

        var fans = await client.Users.GetFansAsync(43, 3);

        Assert.AreEqual(21L, fans[0].UserId);
        Assert.AreEqual(3, fans.Page.CurrentPage);
        Assert.IsFalse(fans.Page.HasMore);
        transport.AssertComplete(path);
    }

    [TestMethod]
    public async Task BlacklistPermissionsAndLegacyMutesUseSeparateRequestsWithoutTbs()
    {
        const string list = "/c/u/user/userBlackPage";
        const string add = "/c/c/user/userMuteAdd";
        const string remove = "/c/c/user/userMuteDel";
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(list, """
            {"error_code":0,"user_perm_list":[{"id":42,"name":"a","name_show":"A","portrait":"a",
             "perm_list":{"follow":1,"interact":2,"chat":1}}]}
            """);
        transport.ExpectJson(add, ForumLookupTestTransport.SuccessBody, fields => Assert.AreEqual("42", fields["mute_user"]));
        transport.ExpectJson(remove, ForumLookupTestTransport.SuccessBody, fields => Assert.AreEqual("43", fields["mute_user"]));

        var permissions = await client.Users.GetBlacklistAsync();
        Assert.AreEqual(42L, permissions[0].UserId);
        Assert.IsTrue(permissions[0].BlockFollow);
        Assert.IsFalse(permissions[0].BlockInteract);
        Assert.IsTrue(permissions[0].BlockChat);
        Assert.IsTrue(await client.Users.AddBlacklistOldAsync(42));
        Assert.IsTrue(await client.Users.RemoveBlacklistOldAsync(43));

        transport.AssertComplete(list, add, remove);
    }

    [TestMethod]
    public async Task SetBlacklistForwardsUserAndPermissionFlagsOverHttp()
    {
        var http = new RecordingHttpCore(new SetUserBlackResIdl { Error = new Error() }.ToByteArray());
        var ws = new SessionStateRecordingWsCore();
        using var session = new TiebaClientSession(new TiebaOptions { Bduss = ValidBduss }, http, ws);

        var result = await CreateUsers(session).SetBlacklistAsync(42, BlacklistType.Chat | BlacklistType.Follow);

        Assert.IsTrue(result);
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual("/c/c/user/setUserBlack?cmd=309697", http.LastUri?.PathAndQuery);
        var request = SetUserBlackReqIdl.Parser.ParseFrom(http.LastAppProtoData).Data;
        Assert.AreEqual(42L, request.BlackUid);
        Assert.AreEqual(1, request.PermList.Follow);
        Assert.AreEqual(2, request.PermList.Interact);
        Assert.AreEqual(1, request.PermList.Chat);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.WebSocketOnly)]
    [DataRow(TiebaTransportMode.Auto)]
    public async Task LegacyBlacklistPreservesPaginationAcrossWebSocketAndHttpFallback(TiebaTransportMode mode)
    {
        var response = new UserMuteQueryResIdl
        {
            Error = new Error(),
            Data = new UserMuteQueryResIdl.Types.DataRes
            {
                MuteUser = { new UserMuteQueryResIdl.Types.DataRes.Types.MuteUser { UserId = 44, MuteTime = 55 } },
                Page = new Page { CurrentPage = 4, HasPrev = 1 }
            }
        }.ToByteArray();
        var http = new RecordingHttpCore(response);
        var ws = new RecordingWsCore(() =>
        {
            Assert.AreEqual(0, http.SendAppProtoCount);
            if (mode == TiebaTransportMode.Auto)
                throw new TiebaWebSocketUnavailableException("offline");
            return CreateWsResponse(response);
        });
        var options = new TiebaOptions { Bduss = ValidBduss, TransportMode = mode };
        using var session = new TiebaClientSession(options, http, ws);

        var users = await CreateUsers(session).GetBlacklistOldAsync(4, 7);

        Assert.AreEqual(44L, users[0].UserId);
        Assert.AreEqual(55, users[0].UntilTime);
        Assert.AreEqual(4, users.Page.CurrentPage);
        Assert.AreEqual(mode == TiebaTransportMode.Http ? 0 : 1, ws.SendCount);
        Assert.AreEqual(mode == TiebaTransportMode.WebSocketOnly ? 0 : 1, http.SendAppProtoCount);
        if (mode != TiebaTransportMode.Http)
            Assert.AreEqual(303028, ws.LastCommand);
        if (mode != TiebaTransportMode.WebSocketOnly)
            Assert.AreEqual("/c/u/user/userMuteQuery?cmd=303028", http.LastUri?.PathAndQuery);
        if (mode == TiebaTransportMode.Auto)
            CollectionAssert.AreEqual(ws.LastWsData, http.LastAppProtoData);
        var bytes = mode == TiebaTransportMode.WebSocketOnly ? ws.LastWsData : http.LastAppProtoData;
        var request = UserMuteQueryReqIdl.Parser.ParseFrom(bytes).Data;
        Assert.AreEqual(4u, request.Pn);
        Assert.AreEqual(7u, request.Rn);
    }

    [TestMethod]
    public async Task GuestGetsFaultedTasksForAuthenticatedOperationsBeforeAnyRequest()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;
        Task[] tasks =
        [
            users.FollowAsync("fixture"), users.UnfollowAsync("fixture"), users.RemoveFanAsync(42),
            users.GetFansAsync(42), users.GetBlacklistAsync(), users.GetBlacklistOldAsync(),
            users.SetBlacklistAsync(42), users.AddBlacklistOldAsync(42), users.RemoveBlacklistOldAsync(42)
        ];

        foreach (var task in tasks)
            await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => task);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task InvalidArgumentsFaultTasksBeforeAuthenticationInParameterOrder()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;
        (Task Task, string Parameter)[] cases =
        [
            (users.GetFollowsAsync(0, 0), "userId"), (users.GetFansAsync(0, 0), "userId"),
            (users.GetFollowsAsync(42, 0), "pn"), (users.GetFansAsync(42, 0), "pn"),
            (users.GetBlacklistOldAsync(0, 0), "pn"), (users.GetBlacklistOldAsync(1, 0), "rn"),
            (users.SetBlacklistAsync(0), "userId"), (users.AddBlacklistOldAsync(0), "userId"),
            (users.RemoveBlacklistOldAsync(0), "userId"), (users.RemoveFanAsync(0), "userId")
        ];

        foreach (var (task, parameter) in cases)
        {
            var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => task);
            Assert.AreEqual(parameter, error.ParamName);
        }
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task ProfileAndRelationQueriesPreserveArgumentOrderAndValues()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;
        (Task Task, string Parameter, object Value)[] cases =
        [
            (users.GetUserInfoWebAsync(-2), "userId", -2L),
            (users.GetHomepageAsync(-3, -4), "userId", -3L),
            (users.GetHomepageAsync(1, -4), "pn", -4),
            (users.GetRankUsersAsync("fixture", -5), "pn", -5),
            (users.GetFollowsAsync(-6, -7), "userId", -6L),
            (users.GetFansAsync(1, -7), "pn", -7)
        ];

        foreach (var (task, parameter, value) in cases)
        {
            var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => task);
            Assert.AreEqual(parameter, error.ParamName);
            Assert.AreEqual(value, error.ActualValue);
        }
        var blank = users.GetRankUsersAsync(" ", 0);
        var nameError = await Assert.ThrowsExactlyAsync<ArgumentException>(() => blank);
        Assert.AreEqual("fname", nameError.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task HomepageAcceptsFirstPositiveIdAndPageBeforeDispatch()
    {
        var response = new ProfileResIdl { Error = new Error { Errorno = 403, Errmsg = "denied" } };
        var http = new RecordingHttpCore(response.ToByteArray());
        var options = new TiebaOptions { TransportMode = TiebaTransportMode.Http };
        using var session = new TiebaClientSession(options, http, new SessionStateRecordingWsCore());

        var pending = CreateUsers(session).GetHomepageAsync(1, 1);
        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => pending);

        Assert.AreEqual(403, error.Code);
        Assert.AreEqual(1, http.SendAppProtoCount);
        var request = ProfileReqIdl.Parser.ParseFrom(http.LastAppProtoData).Data;
        Assert.AreEqual(1L, request.Uid);
        Assert.AreEqual(1u, request.Pn);
    }

    [TestMethod]
    public async Task PreCancellationReturnsCanceledTasksBeforeValidationOrAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;
        var token = new CancellationToken(canceled: true);
        Task[] tasks =
        [
            users.GetUserInfoWebAsync(0, token), users.GetHomepageAsync(0, 0, token),
            users.GetRankUsersAsync(" ", 0, token), users.FollowAsync("", token), users.UnfollowAsync("", token), users.RemoveFanAsync(0, token),
            users.GetFollowsAsync(0, 0, token), users.GetFansAsync(0, 0, token), users.GetBlacklistAsync(token),
            users.GetBlacklistOldAsync(0, 0, token), users.SetBlacklistAsync(0, BlacklistType.All, token),
            users.AddBlacklistOldAsync(0, token), users.RemoveBlacklistOldAsync(0, token)
        ];

        foreach (var task in tasks)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task);
            Assert.AreEqual(token, error.CancellationToken);
            Assert.IsTrue(task.IsCanceled);
        }
        transport.AssertComplete();
    }

    private static UserModule CreateUsers(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        return new UserModule(new UserProtocol(dispatcher, new ForumIdentityResolver(dispatcher, new ForumInfoCache())));
    }
}
