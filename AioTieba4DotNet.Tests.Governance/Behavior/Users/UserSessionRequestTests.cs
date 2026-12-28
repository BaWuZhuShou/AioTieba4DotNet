#nullable enable
using System;
using System.Net.Http;
using System.Threading.Tasks;
using AioTieba4DotNet.Api.GetSelfInfoInitNickname;
using AioTieba4DotNet.Api.GetUserForumInfo;
using AioTieba4DotNet.Api.Login;
using AioTieba4DotNet.Api.SetProfile;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Users;

[TestClass]
public sealed class UserSessionRequestTests
{
    private const string InitPath = "/c/s/initNickname";
    private const string IndexPath = "/mo/q/newmoindex";
    private const string NicknamePath = "/mo/q/submit/modifyNickname";
    private const string ProfilePath = "/c/c/profile/modify";

    [TestMethod]
    public async Task FailedLoginDoesNotPublishTbs()
    {
        var error = await AssertRejectedLoginAsync<TieBaServerException>("""
            {"error_code":403,"error_msg":"denied","user":{},"anti":{"tbs":"discard"}}
            """);
        Assert.AreEqual(403, error.Code);
        Assert.Contains("denied", error.Message);
    }

    [TestMethod]
    public async Task LoginPublishesTheNewTbsAfterReceivingUserAndToken()
    {
        using var transport = new ForumLookupTestTransport();
        var runtime = CreateRuntime(transport);
        using var client = new TiebaClient(runtime);
        var account = runtime.Session.RequireAuthenticatedAccount(nameof(client.Users.LoginAsync));
        runtime.Session.UpdateTbs("previous");
        transport.ExpectJson(LoginPath, """
            {"error_code":0,"user":{"id":35,"name":"reader","portrait":"tb.avatar?size=1"},"anti":{"tbs":"fresh"}}
            """, form =>
        {
            Assert.AreEqual("previous", account.Tbs);
            Assert.AreEqual("previous", runtime.Session.CurrentState.Tbs);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
            Assert.AreEqual(ValidBduss, form["bdusstoken"]);
        });

        var login = await client.Users.LoginAsync();

        Assert.AreEqual(35L, login.User.UserId);
        Assert.AreEqual("reader", login.User.UserName);
        Assert.AreEqual("tb.avatar", login.User.Portrait);
        Assert.AreEqual("fresh", login.Tbs);
        Assert.AreEqual("fresh", account.Tbs);
        Assert.AreEqual("fresh", runtime.Session.CurrentState.Tbs);
        Assert.AreEqual(TiebaSessionResourceState.Ready, runtime.Session.CurrentState.TbsState);
        Assert.AreEqual("fresh", await client.Users.GetTbsAsync());
        transport.AssertComplete(LoginPath);
    }

    [TestMethod]
    [DataRow("""{"anti":{"tbs":"discard"}}""")]
    [DataRow("""{"user":null,"anti":{"tbs":"discard"}}""")]
    [DataRow("""{"user":{},"anti":null}""")]
    [DataRow("""{"user":{},"anti":{}}""")]
    public async Task IncompleteLoginFailsDuringParsingAndRetainsPreviousTbs(string body)
    {
        await AssertRejectedLoginAsync<NullReferenceException>(body);
    }

    [TestMethod]
    [DataRow("""{"user":{}}""", null)]
    [DataRow("""{"user":{},"anti":{"tbs":null}}""", "")]
    [DataRow("""{"user":{},"anti":{"tbs":" "}}""", " ")]
    public async Task EmptyLoginTokensReachSessionValidationWithoutOverwritingTbs(string body, string? rawToken)
    {
        using var transport = new ForumLookupTestTransport();
        var runtime = CreateRuntime(transport);
        using var session = runtime.Session;
        transport.ExpectJson(LoginPath, body);

        var result = await new Login(session.HttpCore).RequestAsync();

        Assert.AreEqual(rawToken, result.Tbs);
        Assert.IsNull(session.CurrentState.Tbs);
        transport.AssertComplete(LoginPath);
        await AssertRejectedLoginAsync<TiebaConfigurationException>(body);
    }

    [TestMethod]
    public async Task InvalidLoginJsonRetainsPreviousTbs()
    {
        await AssertRejectedLoginAsync<JsonReaderException>("{");
    }

    [TestMethod]
    [DataRow("""{"error_code":0}""", """{"no":0}""")]
    [DataRow("""{"error_code":0,"user_info":null}""", """{"no":0,"data":null}""")]
    public async Task MissingSelfRecordsUseEmptyProfiles(string init, string index)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(InitPath, init, form =>
        {
            Assert.AreEqual(ValidBduss, form["BDUSS"]);
            Assert.AreEqual("12.64.1.1", form["_client_version"]);
        });
        transport.ExpectJson(IndexPath, index, query => Assert.AreEqual("1", query["need_user"]));

        var nickname = await client.Users.GetSelfInfoInitNicknameAsync();
        var self = await client.Users.GetSelfInfoMoIndexAsync();

        Assert.AreEqual("", nickname.NickNameOld);
        Assert.AreEqual(0L, nickname.TiebaUid);
        Assert.AreEqual(0L, self.UserId);
        Assert.AreEqual("", self.Portrait);
        transport.AssertComplete(InitPath, IndexPath);
    }

    [TestMethod]
    public async Task MoIndexRejectsWebErrorsEvenIfAppCodeIsZero()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(IndexPath, """{"error_code":0,"no":51,"error":"unavailable","data":{"id":21}}""");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Users.GetSelfInfoMoIndexAsync());

        Assert.AreEqual(51, error.Code);
        Assert.Contains("unavailable", error.Message);
        transport.AssertComplete(IndexPath);
    }

    [TestMethod]
    public async Task GuestIsRejectedBeforeAuthenticatedRequests()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;

        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.LoginAsync());
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.GetTbsAsync());
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.GetSelfInfoInitNicknameAsync());
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.GetUserInfoWebAsync(10));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.GetUserForumInfoAsync(17, "avatar"));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.SetNicknameAsync("nick"));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => users.SetProfileAsync("nick", "", Gender.Male));
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task RawFormsWithoutAnAccountSendEmptyBduss()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("offline"));
        transport.ExpectJson(InitPath, """{"user_info":{"name_show":"old"}}""",
            form => Assert.AreEqual("", form["BDUSS"]));
        transport.ExpectJson(UserForumPath, """{"data":{"user_forum_info":{"level_id":3}}}""",
            form => Assert.AreEqual("", form["BDUSS"]));
        transport.ExpectJson(ProfilePath, SuccessBody, form => Assert.AreEqual("", form["BDUSS"]));

        Assert.AreEqual("old", (await new GetSelfInfoInitNickname(http).RequestAsync()).NickNameOld);
        Assert.AreEqual(3, (await new GetUserForumInfo(http).RequestAsync(17, "avatar")).Level);
        Assert.IsTrue(await new SetProfile(http).RequestAsync("nick", "bio", Gender.Female));
        transport.AssertComplete(InitPath, UserForumPath, ProfilePath);
    }

    [TestMethod]
    public async Task LegacyNicknameUsesEscapedQueryAndAnEmptyPostBody()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.Expect(NicknamePath, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("?nickname=A%20%26%2B%3F&tbs=1", request.RequestUri!.Query);
            Assert.AreEqual("", await request.Content!.ReadAsStringAsync(ct));
            return JsonResponse("""{"no":0,"error_code":44}""");
        });

        Assert.IsTrue(await client.Users.SetNicknameAsync("A &+?"));
        transport.AssertComplete(NicknamePath);
    }

    [TestMethod]
    [DataRow(Gender.Male, "1")]
    [DataRow(Gender.Female, "2")]
    public async Task ProfileUpdateSubmitsAllFieldsOnce(Gender gender, string sex)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(ProfilePath, """{"error_code":0,"no":45}""", form =>
        {
            Assert.AreEqual(ValidBduss, form["BDUSS"]);
            Assert.AreEqual("A & B", form["nick_name"]);
            Assert.AreEqual("签名+1", form["intro"]);
            Assert.AreEqual(sex, form["sex"]);
        });

        Assert.IsTrue(await client.Users.SetProfileAsync("A & B", "签名+1", gender));
        transport.AssertComplete(ProfilePath);
    }

    [TestMethod]
    public async Task RejectedProfileWritesUseEndpointSpecificErrorsWithoutRetry()
    {
        using var transport = new ForumLookupTestTransport();
        var runtime = CreateRuntime(transport);
        using var client = new TiebaClient(runtime);
        runtime.Session.UpdateTbs("previous");
        const string response = """{"no":41,"error":"taken","error_code":42,"error_msg":"blocked"}""";
        transport.ExpectJson(NicknamePath, response);
        transport.ExpectJson(ProfilePath, response);

        var nickname = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Users.SetNicknameAsync("nick"));
        var update = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Users.SetProfileAsync("nick", "sign", Gender.Female));

        Assert.AreEqual(41, nickname.Code);
        Assert.Contains("taken", nickname.Message);
        Assert.AreEqual(42, update.Code);
        Assert.Contains("blocked", update.Message);
        Assert.AreEqual("previous", await client.Users.GetTbsAsync());
        transport.AssertComplete(NicknamePath, ProfilePath);
    }

    [TestMethod]
    public async Task ProfileWritesValidateNicknameBeforeGenderAndAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var users = client.Users;

        var legacy = await Assert.ThrowsExactlyAsync<ArgumentException>(() => users.SetNicknameAsync(" "));
        var nickname = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => users.SetProfileAsync("", "sign", Gender.Unknown));
        var gender = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => users.SetProfileAsync("nick", "sign", Gender.Unknown));

        Assert.AreEqual("nickName", legacy.ParamName);
        Assert.AreEqual("nickName", nickname.ParamName);
        Assert.AreEqual("gender", gender.ParamName);
        Assert.AreEqual(Gender.Unknown, gender.ActualValue);
        transport.AssertComplete();
    }

    private static async Task<T> AssertRejectedLoginAsync<T>(string body) where T : Exception
    {
        const string previousTbs = "previous";
        using var transport = new ForumLookupTestTransport();
        var runtime = CreateRuntime(transport);
        using var client = new TiebaClient(runtime);
        var account = runtime.Session.RequireAuthenticatedAccount(nameof(client.Users.LoginAsync));
        runtime.Session.UpdateTbs(previousTbs);
        transport.ExpectJson(LoginPath, body);

        var error = await Assert.ThrowsExactlyAsync<T>(() => client.Users.LoginAsync());

        Assert.AreEqual(previousTbs, account.Tbs);
        Assert.AreEqual(previousTbs, runtime.Session.CurrentState.Tbs);
        Assert.AreEqual(TiebaSessionResourceState.Ready, runtime.Session.CurrentState.TbsState);
        Assert.AreEqual(previousTbs, await client.Users.GetTbsAsync());
        transport.AssertComplete(LoginPath);
        return error;
    }

    private static TiebaClientRuntime CreateRuntime(ForumLookupTestTransport transport) =>
        TiebaClientComposition.CreateForDependencyInjection(transport).CreateRuntime(
            new TiebaOptions { Bduss = ValidBduss, TransportMode = TiebaTransportMode.Http });
}
