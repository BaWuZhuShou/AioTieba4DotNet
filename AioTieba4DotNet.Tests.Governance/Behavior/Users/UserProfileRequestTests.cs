#nullable enable
using System;
using System.Threading.Tasks;
using AioTieba4DotNet.Api.GetUInfoGetUserInfoApp;
using AioTieba4DotNet.Api.Profile.GetUInfoProfile;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Users;

[TestClass]
public sealed class UserProfileRequestTests
{
    private const string WebPath = "/im/pcmsg/query/getUserInfo";
    private const string PanelPath = "/home/get/panel";
    private const string JsonPath = "/i/sys/user_json";

    [TestMethod]
    public async Task ForumLevelUsesIdAndPortrait()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(UserForumPath, """
            {"data":{"user_info":{"id":35},"forum_info":{"forum_name":"test"},"user_forum_info":{"level_id":9}}}
            """, form =>
        {
            Assert.AreEqual("17", form["forum_id"]);
            Assert.AreEqual("avatar", form["friend_portrait"]);
            Assert.AreEqual(ValidBduss, form["BDUSS"]);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
        });

        var result = await client.Users.GetUserForumInfoAsync(17, "avatar");

        Assert.AreEqual(35L, result.User.UserId);
        Assert.AreEqual("test", result.Fname);
        Assert.AreEqual(9, result.Level);
        transport.AssertComplete(UserForumPath);
    }

    [TestMethod]
    [DataRow("""{"error_code":19,"error_msg":"primary","error":"secondary","errmsg":"last","data":{}}""", "primary")]
    [DataRow("""{"error_code":19,"error_msg":null,"error":"secondary","errmsg":"last"}""", "secondary")]
    [DataRow("""{"error_code":19,"error":null,"errmsg":"last"}""", "last")]
    [DataRow("""{"error_code":19,"error_msg":"","error":"ignored"}""", "")]
    [DataRow("""{"error_code":19}""", "")]
    public async Task ForumErrorsPreferFirstNonNullMessageBeforeMappingData(string body, string message)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(UserForumPath, body);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Users.GetUserForumInfoAsync(17, "avatar"));

        Assert.AreEqual(19, error.Code);
        Assert.EndsWith($"Message: {message}", error.Message);
        transport.AssertComplete(UserForumPath);
    }

    [TestMethod]
    [DataRow("""{"error_code":0,"error_msg":"ignored"}""")]
    [DataRow("""{"data":null}""")]
    public async Task MissingForumDataReturnsAnEmptyRecord(string body)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(UserForumPath, body);

        var result = await client.Users.GetUserForumInfoAsync(17, "avatar");

        Assert.AreEqual(0, result.Level);
        Assert.AreEqual(0L, result.User.UserId);
        Assert.AreEqual("", result.Fname);
        transport.AssertComplete(UserForumPath);
    }

    [TestMethod]
    public async Task ExplicitNullForumCodeIsNotAnAbsentCode()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(UserForumPath, """{"error_code":null}""");

        await Assert.ThrowsExactlyAsync<InvalidCastException>(() => client.Users.GetUserForumInfoAsync(17, "avatar"));

        transport.AssertComplete(UserForumPath);
    }

    [TestMethod]
    public async Task InvalidForumAndPortraitAreRejectedBeforeAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;

        var forum = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => users.GetUserForumInfoAsync(0, ""));
        var portrait = await Assert.ThrowsExactlyAsync<ArgumentException>(() => users.GetUserForumInfoAsync(17, " "));

        Assert.AreEqual("fid", forum.ParamName);
        Assert.AreEqual(0UL, forum.ActualValue);
        Assert.AreEqual("portrait", portrait.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(-4L)]
    public async Task NonPositiveTiebaUidIsRejectedBeforeLookup(long tiebaUid)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();

        var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => client.Users.GetUserByTiebaUidAsync(tiebaUid));

        Assert.AreEqual("tiebaUid", error.ParamName);
        Assert.AreEqual(tiebaUid, error.ActualValue);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow("用户 + 1", "un", "id")]
    [DataRow("tb.avatar", "id", "un")]
    public async Task PanelPostsOnlyTheMatchingIdentifier(string input, string field, string excluded)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectJson(PanelPath, """{"no":0,"data":{"name":"reader","portrait":"tb.photo?size=1"}}""", form =>
        {
            Assert.AreEqual(input, form[field]);
            Assert.IsFalse(form.ContainsKey(excluded));
        });

        var user = await client.Users.GetPanelInfoAsync(input);

        Assert.AreEqual("reader", user.UserName);
        Assert.AreEqual("tb.photo", user.Portrait);
        transport.AssertComplete(PanelPath);
    }

    [TestMethod]
    public async Task UserJsonLooksUpUtf8NameAndReadsCreator()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectJson(JsonPath, """{"creator":{"id":52,"name":"reader","name_show":"alias"}}""", query =>
        {
            Assert.AreEqual("用户 + 1", query["un"]);
            Assert.AreEqual("utf-8", query["ie"]);
        });

        var user = await client.Users.GetUserInfoJsonAsync("用户 + 1");

        Assert.AreEqual(52L, user.UserId);
        Assert.AreEqual("reader", user.UserName);
        Assert.AreEqual("alias", user.NickNameNew);
        transport.AssertComplete(JsonPath);
    }

    [TestMethod]
    public async Task WebLookupUsesChatUidAndReadsChatUser()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(WebPath, """{"errno":0,"chatUser":{"uid":33,"uname":"reader","portrait":"tb.photo"}}""",
            query => Assert.AreEqual("32", query["chatUid"]));

        var user = await client.Users.GetUserInfoWebAsync(32);

        Assert.AreEqual(33L, user.UserId);
        Assert.AreEqual("reader", user.UserName);
        Assert.AreEqual("tb.photo", user.Portrait);
        transport.AssertComplete(WebPath);
    }

    [TestMethod]
    [DataRow(JsonPath, "", -1)]
    [DataRow(JsonPath, "{}", -1)]
    [DataRow(JsonPath, """{"creator":null}""", -1)]
    [DataRow(PanelPath, "{}", -1)]
    [DataRow(PanelPath, """{"data":null}""", -1)]
    [DataRow(PanelPath, """{"no":43,"error_code":0}""", 43)]
    [DataRow(WebPath, "{}", -1)]
    [DataRow(WebPath, """{"chatUser":null}""", -1)]
    [DataRow(WebPath, """{"errno":44,"error_code":0}""", 44)]
    public async Task LookupUsesServiceErrorBeforeMissingRecordError(string path, string body, int code)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: path == WebPath);
        transport.ExpectJson(path, body);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => path switch
        {
            WebPath => client.Users.GetUserInfoWebAsync(32),
            PanelPath => client.Users.GetPanelInfoAsync("reader"),
            JsonPath => client.Users.GetUserInfoJsonAsync("reader"),
            _ => throw new ArgumentOutOfRangeException(nameof(path))
        });

        Assert.AreEqual(code, error.Code);
        transport.AssertComplete(path);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.WebSocketOnly)]
    [DataRow(TiebaTransportMode.Auto)]
    public async Task AppLookupSendsUserIdAndReadsAppUser(TiebaTransportMode mode)
    {
        var response = new GetUserInfoResIdl
        {
            Error = new Error(),
            Data = new GetUserInfoResIdl.Types.DataRes { User = new User { Id = 85, Name = "app" } }
        };

        var (user, request) = await CaptureAsync(mode, response, "/c/u/user/getuserinfo", 303024,
            users => users.GetUserInfoAppAsync(84));

        Assert.AreEqual(84L, GetUserInfoReqIdl.Parser.ParseFrom(request).Data.UserId);
        Assert.AreEqual(85L, user.UserId);
        Assert.AreEqual("app", user.UserName);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.WebSocketOnly)]
    [DataRow(TiebaTransportMode.Auto)]
    public async Task TiebaUidIsSentAsDecimalTextAndResolvedToAUserId(TiebaTransportMode mode)
    {
        var response = new GetUserByTiebaUidResIdl
        {
            Error = new Error(),
            Data = new GetUserByTiebaUidResIdl.Types.DataRes { User = new User { Id = 31, TiebaUid = "5000000001" } }
        };

        var (user, request) = await CaptureAsync(mode, response, "/c/u/user/getUserByTiebaUid", 309702,
            users => users.GetUserByTiebaUidAsync(5000000001L));

        var data = GetUserByTiebaUidReqIdl.Parser.ParseFrom(request).Data;
        Assert.AreEqual("5000000001", data.TiebaUid);
        Assert.AreEqual("12.64.1.1", data.Common.ClientVersion);
        Assert.AreEqual(31L, user.UserId);
        Assert.AreEqual(5000000001L, user.TiebaUid);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http, null)]
    [DataRow(TiebaTransportMode.WebSocketOnly, null)]
    [DataRow(TiebaTransportMode.Auto, null)]
    [DataRow(TiebaTransportMode.Http, "reader")]
    [DataRow(TiebaTransportMode.WebSocketOnly, "tb.avatar")]
    [DataRow(TiebaTransportMode.Auto, "tb.avatar")]
    public async Task ProfileSelectsOneIdentifierAndUsesMetadataPage(TiebaTransportMode mode, string? text)
    {
        var (profile, request) = await CaptureAsync(mode, ProfileResponse(), "/c/u/user/profile", 303012,
            users => text is null ? users.GetProfileAsync(71) : users.GetProfileAsync(text));

        var data = ProfileReqIdl.Parser.ParseFrom(request).Data;
        Assert.AreEqual(text is null ? 71L : 0L, data.Uid);
        Assert.AreEqual(text ?? "", data.FriendUidPortrait);
        Assert.AreEqual(2, data.Common.ClientType);
        Assert.AreEqual("12.64.1.1", data.Common.ClientVersion);
        Assert.AreEqual(1u, data.NeedPostCount);
        Assert.AreEqual(1, data.Page);
        Assert.AreEqual(0u, data.Pn);
        Assert.AreEqual(72L, profile.UserId);
        Assert.AreEqual("owner", profile.UserName);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.WebSocketOnly)]
    [DataRow(TiebaTransportMode.Auto)]
    public async Task HomepageUsesPnAndAttachesOwnerToThreads(TiebaTransportMode mode)
    {
        var (homepage, request) = await CaptureAsync(mode, ProfileResponse(), "/c/u/user/profile", 303012,
            users => users.GetHomepageAsync(71, 4));

        var data = ProfileReqIdl.Parser.ParseFrom(request).Data;
        Assert.AreEqual(71L, data.Uid);
        Assert.AreEqual(2, data.Common.ClientType);
        Assert.AreEqual("12.64.1.1", data.Common.ClientVersion);
        Assert.AreEqual(1u, data.NeedPostCount);
        Assert.AreEqual(0, data.Page);
        Assert.AreEqual(4u, data.Pn);
        Assert.AreEqual(72L, homepage.User.UserId);
        Assert.AreEqual(86L, homepage[0].Tid);
        Assert.AreSame(homepage.User, homepage[0].User);
    }

    [TestMethod]
    public async Task RawProfileAcceptsLongIdsButRejectsUnsignedIdsBeforeSending()
    {
        var http = new RecordingHttpCore(ProfileResponse().ToByteArray());
        var ws = new RecordingWsCore(() => throw new AssertFailedException());

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new GetUInfoProfile<uint>(http, ws).RequestAsync(17u));
        Assert.AreEqual(0, http.SendAppProtoCount);

        var profile = await new GetUInfoProfile<long>(http, ws).RequestAsync(6000000002L);

        Assert.AreEqual(6000000002L, ProfileReqIdl.Parser.ParseFrom(http.LastAppProtoData).Data.Uid);
        Assert.AreEqual(72L, profile.UserId);
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual(0, ws.SendCount);
    }

    [TestMethod]
    public async Task RawAppRequestUsesHttpAndChecksServerErrorBeforeMissingData()
    {
        var response = new GetUserInfoResIdl { Error = new Error { Errorno = 87, Errmsg = "missing" } };
        var http = new RecordingHttpCore(response.ToByteArray());
        var ws = new RecordingWsCore(() => throw new AssertFailedException());

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => new GetUInfoGetUserInfoApp(http, ws).RequestAsync(76));

        Assert.AreEqual(87, error.Code);
        Assert.Contains("missing", error.Message);
        Assert.AreEqual(76L, GetUserInfoReqIdl.Parser.ParseFrom(http.LastAppProtoData).Data.UserId);
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual(0, ws.SendCount);
    }

    [TestMethod]
    public async Task ProfileBusinessAndParsingFailuresDoNotTriggerHttpFallback()
    {
        var http = new RecordingHttpCore(ProfileResponse().ToByteArray());
        var response = new ProfileResIdl { Error = new Error { Errorno = 48, Errmsg = "private" } }.ToByteArray();
        var ws = new RecordingWsCore(() => CreateWsResponse(response));
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = TiebaTransportMode.Auto }, http, ws);
        var users = CreateUsers(session);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => users.GetProfileAsync(71));
        Assert.AreEqual(48, error.Code);
        Assert.Contains("private", error.Message);

        response = new ProfileResIdl { Error = new Error(), Data = new ProfileResIdl.Types.DataRes() }.ToByteArray();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => users.GetProfileAsync("reader"));

        response = [0x80];
        await Assert.ThrowsExactlyAsync<InvalidProtocolBufferException>(() => users.GetHomepageAsync(71));
        Assert.AreEqual(3, ws.SendCount);
        Assert.AreEqual(0, http.SendAppProtoCount);
    }

    [TestMethod]
    public async Task TiebaUidServiceErrorTakesPrecedenceOverMissingUser()
    {
        var response = new GetUserByTiebaUidResIdl { Error = new Error { Errorno = 29, Errmsg = "unknown" } };
        var http = new RecordingHttpCore(response.ToByteArray());
        var ws = new RecordingWsCore(() => CreateWsResponse(response.ToByteArray()));
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = TiebaTransportMode.Auto }, http, ws);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => CreateUsers(session).GetUserByTiebaUidAsync(1));

        Assert.AreEqual(29, error.Code);
        Assert.Contains("unknown", error.Message);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(0, http.SendAppProtoCount);
    }

    private static ProfileResIdl ProfileResponse() => new()
    {
        Error = new Error(),
        Data = new ProfileResIdl.Types.DataRes
        {
            User = new User { Id = 72, Name = "owner" },
            PostList = { new PostInfoList { ThreadId = 86, Title = "topic" } }
        }
    };

    private static UserModule CreateUsers(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        return new UserModule(new UserProtocol(dispatcher, new ForumIdentityResolver(dispatcher, new ForumInfoCache())));
    }

    private static async Task<(T Result, byte[] Request)> CaptureAsync<T>(TiebaTransportMode mode, IMessage response,
        string path, int command, Func<IUserModule, Task<T>> execute)
    {
        var bytes = response.ToByteArray();
        var http = new RecordingHttpCore(bytes);
        var ws = new RecordingWsCore(() =>
        {
            Assert.AreEqual(0, http.SendAppProtoCount);
            if (mode == TiebaTransportMode.Auto)
                throw new TiebaWebSocketUnavailableException("offline");
            return CreateWsResponse(bytes);
        });
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = mode }, http, ws);

        var result = await execute(CreateUsers(session));

        Assert.AreEqual(mode == TiebaTransportMode.Http ? 0 : 1, ws.SendCount);
        Assert.AreEqual(mode == TiebaTransportMode.WebSocketOnly ? 0 : 1, http.SendAppProtoCount);
        if (mode != TiebaTransportMode.Http)
            Assert.AreEqual(command, ws.LastCommand);
        if (mode == TiebaTransportMode.WebSocketOnly)
            return (result, ws.LastWsData);

        Assert.AreEqual($"{path}?cmd={command}", http.LastUri?.PathAndQuery);
        if (mode == TiebaTransportMode.Auto)
            CollectionAssert.AreEqual(ws.LastWsData, http.LastAppProtoData);
        return (result, http.LastAppProtoData);
    }
}
