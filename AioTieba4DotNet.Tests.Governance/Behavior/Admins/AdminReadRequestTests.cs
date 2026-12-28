#nullable enable
using System;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Models.Admins;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Transport.Http;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;
using BawuTeam = GetBawuInfoResIdl.Types.DataRes.Types.BawuTeam;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Admins;

[TestClass]
public sealed class AdminReadRequestTests
{
    private const string Forum = "合成吧";
    private const string InfoPath = "/c/f/forum/getBawuInfo";
    private const string PermissionPath = "/mo/q/getAuthToolPerm";
    private const string BlacklistPath = "/bawu2/platform/listBlackUser";
    private const string BlocksPath = "/mo/q/bawublock";
    private const string AppealsPath = "/mo/q/getBawuAppealList";

    [TestMethod]
    [DataRow(TiebaTransportMode.Http)]
    [DataRow(TiebaTransportMode.Auto)]
    public async Task AnonymousTeamReadUsesHttpDirectlyOrAfterUnavailableSocket(TiebaTransportMode mode)
    {
        using var transport = new ForumLookupTestTransport();
        var ws = new RecordingWsCore(() => throw new TiebaWebSocketUnavailableException("offline"));
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = mode },
            new HttpCore(transport.CreateClient("team")), ws);
        var admins = new AdminModule(AdminTestFixture.CreateProtocol(session));
        transport.ExpectFid(Forum, 101);
        transport.Expect(InfoPath, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("http://tiebac.baidu.com/c/f/forum/getBawuInfo?cmd=301007", request.RequestUri!.AbsoluteUri);
            var payload = await MultipartProtobuf.ReadAsync(request, ct);
            var body = await request.Content!.ReadAsByteArrayAsync(ct);
            var header = "Content-Disposition: form-data; name=\"data\"; filename=\"file\"\r\n"u8;
            Assert.IsGreaterThanOrEqualTo(0, body.AsSpan().IndexOf(header));
            AssertTeamRequest(payload);
            if (mode == TiebaTransportMode.Auto)
            {
                Assert.AreEqual(301007, ws.LastCommand);
                CollectionAssert.AreEqual(ws.LastWsData, payload);
            }
            return new HttpResponseMessage { Content = new ByteArrayContent(TeamResponse()) };
        });

        var team = await admins.GetBawuInfoAsync(Forum);

        Assert.AreEqual(mode == TiebaTransportMode.Auto ? 1 : 0, ws.SendCount);
        Assert.HasCount(1, team.Managers);
        Assert.AreEqual(708L, team.Managers[0].UserId);
        Assert.AreEqual("小吧甲", team.Managers[0].ShowName);
        transport.AssertComplete(FidPath, InfoPath);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SocketTeamReadChecksErrorBeforeDataAndDoesNotRetryBusinessFailure(bool denied)
    {
        using var transport = new ForumLookupTestTransport();
        var response = denied
            ? new GetBawuInfoResIdl { Error = new Error { Errorno = 403, Errmsg = "禁止查看团队" } }.ToByteArray()
            : TeamResponse();
        var ws = new RecordingWsCore(() => CreateWsResponse(response));
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = TiebaTransportMode.Auto },
            new HttpCore(transport.CreateClient("team")), ws);
        var admins = new AdminModule(AdminTestFixture.CreateProtocol(session));
        transport.ExpectFid(Forum, 101);

        if (denied)
        {
            var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => admins.GetBawuInfoAsync(Forum));
            Assert.AreEqual(403, error.Code);
            Assert.Contains("禁止查看团队", error.Message);
        }
        else
        {
            var team = await admins.GetBawuInfoAsync(Forum);
            Assert.HasCount(1, team.All);
            Assert.AreEqual("小吧甲", team.Managers[0].ShowName);
            Assert.AreEqual(708L, team.All[0].UserId);
        }

        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(301007, ws.LastCommand);
        AssertTeamRequest(ws.LastWsData);
        transport.AssertComplete(FidPath);
    }

    [TestMethod]
    public async Task PermissionsCombineUserAndThreadSwitchesAndMissingDataGrantsNothing()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid(Forum, 101);
        transport.ExpectJson(PermissionPath, """
            {"no":0,"data":{"perm_setting":{
              "category_user":[{"perm":4,"switch":1},{"perm":5,"switch":0}],
              "category_thread":[{"perm":3,"switch":false},{"perm":2,"switch":true}]}}}
            """, fields =>
        {
            Assert.AreEqual("101", fields["forum_id"]);
            Assert.AreEqual("portrait-7", fields["portrait"]);
        });
        transport.ExpectJson(PermissionPath, """{"no":0}""",
            fields => Assert.AreEqual("portrait-8", fields["portrait"]));
        transport.ExpectJson(PermissionPath, """
            {"no":403,"error":"禁止查询权限","data":{"perm_setting":{"category_user":[{"perm":"invalid","switch":1}]}}}
            """);

        var granted = await client.Admins.GetBawuPermAsync(Forum, "portrait-7");
        var absent = await client.Admins.GetBawuPermAsync(Forum, "portrait-8");
        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Admins.GetBawuPermAsync(Forum, "portrait-9"));

        Assert.AreEqual(BawuPermType.Unblock | BawuPermType.RecoverAppeal, granted.Permissions);
        Assert.AreEqual(BawuPermType.None, absent.Permissions);
        Assert.AreEqual(403, error.Code);
        Assert.Contains("禁止查询权限", error.Message);
        transport.AssertComplete(FidPath, PermissionPath, PermissionPath, PermissionPath);
    }

    [TestMethod]
    public async Task BlacklistUsesForumNameAndRequestedPageWithoutLookup()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(BlacklistPath, "<table></table>", query => Assert.AreEqual("1", query["pn"]));
        transport.Expect(BlacklistPath, (request, _) =>
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            Assert.AreEqual(Forum, query["word"]);
            Assert.AreEqual("3", query["pn"]);
            return Task.FromResult(JsonResponse("""
                <table><tr><td class="left_cell"><a href="/home?id=target"
                  data-user-name="甲" data-user-id="9876543210">甲</a></td></tr></table>
                <div class="tbui_pagination"><li class="active">3</li>(6)</div>
                """));
        });

        Assert.IsEmpty(await client.Admins.GetBawuBlacklistAsync(Forum));
        var users = await client.Admins.GetBawuBlacklistAsync(Forum, 3);

        Assert.HasCount(1, users);
        Assert.AreEqual(9876543210L, users[0].UserId);
        Assert.AreEqual("target", users[0].Portrait);
        Assert.AreEqual(3, users.Page.CurrentPage);
        Assert.IsTrue(users.HasMore);
        transport.AssertComplete(BlacklistPath, BlacklistPath);
    }

    [TestMethod]
    public async Task BlockListSeparatesDefaultAndNamedSearchWithoutTbs()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid(Forum, 101);
        transport.ExpectJson(BlocksPath, """{"no":0,"data":{"content":""}}""", query =>
        {
            Assert.AreEqual("", query["word"]);
            Assert.AreEqual("1", query["pn"]);
        });
        transport.ExpectJson(BlocksPath, """
            {"no":0,"data":{"content":"<li><a attr-uid='702' attr-un='甲' attr-nn='乙' attr-blockday='3'>乙</a></li>",
              "page":{"pn":2,"have_next":1}}}
            """, query =>
        {
            Assert.AreEqual("101", query["fid"]);
            Assert.AreEqual("甲", query["word"]);
            Assert.AreEqual("2", query["pn"]);
        });

        Assert.IsEmpty(await client.Admins.GetBlocksAsync(Forum));
        var blocks = await client.Admins.GetBlocksAsync(Forum, "甲", 2);

        Assert.HasCount(1, blocks);
        Assert.AreEqual(702L, blocks[0].UserId);
        Assert.AreEqual(3, blocks[0].Day);
        Assert.IsTrue(blocks.HasMore);
        transport.AssertComplete(FidPath, BlocksPath, BlocksPath);
    }

    [TestMethod]
    public async Task AppealListPreparesTbsBeforeLookupAndUsesPageSize()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid(Forum, 101);
        transport.ExpectJson(AppealsPath, """{"no":0,"data":{"appeal_list":[]}}""", form =>
        {
            Assert.AreEqual("1", form["pn"]);
            Assert.AreEqual("20", form["rn"]);
        });
        transport.ExpectJson(AppealsPath, """
            {"no":0,"data":{"has_more":1,"appeal_list":[{"appeal_id":"918","user":{"id":702},"appeal_reason":"误封"}]}}
            """, form =>
        {
            Assert.AreEqual("101", form["fid"]);
            Assert.AreEqual("fixture-tbs", form["tbs"]);
            Assert.AreEqual("3", form["pn"]);
            Assert.AreEqual("8", form["rn"]);
        });

        Assert.IsEmpty(await client.Admins.GetUnblockAppealsAsync(Forum));
        var appeals = await client.Admins.GetUnblockAppealsAsync(Forum, 3, 8);

        Assert.HasCount(1, appeals);
        Assert.AreEqual(918L, appeals[0].AppealId);
        Assert.AreEqual(702L, appeals[0].UserId);
        Assert.AreEqual("误封", appeals[0].AppealReason);
        Assert.IsTrue(appeals.HasMore);
        transport.AssertComplete(LoginPath, FidPath, AppealsPath, AppealsPath);
    }

    [TestMethod]
    public async Task InvalidInputPrecedesAuthenticationAndPrivateReadsRequireCredentials()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var admins = client.Admins;
        var size = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => admins.GetUnblockAppealsAsync(Forum, rn: 0));
        Assert.AreEqual("rn", size.ParamName);
        var page = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => admins.GetBawuBlacklistAsync(Forum, 0));
        Assert.AreEqual("pn", page.ParamName);
        var user = await Assert.ThrowsExactlyAsync<ArgumentException>(() => admins.GetBawuPermAsync(Forum, " "));
        Assert.AreEqual("portrait", user.ParamName);
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.GetBawuPermAsync(Forum, "p"));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.GetBlocksAsync(Forum));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.GetBawuBlacklistAsync(Forum));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.GetUnblockAppealsAsync(Forum));
        transport.AssertComplete();
    }

    private static void AssertTeamRequest(byte[] bytes)
    {
        var data = GetBawuInfoReqIdl.Parser.ParseFrom(bytes).Data;
        Assert.AreEqual(101UL, data.Fid);
        Assert.AreEqual("12.64.1.1", data.Common.ClientVersion);
    }

    private static byte[] TeamResponse()
    {
        var role = new BawuTeam.Types.BawuRoleDes
        {
            RoleName = "小吧主",
            RoleInfo = { new BawuTeam.Types.BawuRoleDes.Types.BawuRoleInfoPub { UserId = 708, NameShow = "小吧甲" } }
        };
        return new GetBawuInfoResIdl
        {
            Error = new Error(),
            Data = new GetBawuInfoResIdl.Types.DataRes
            {
                BawuTeamInfo = new BawuTeam { TotalNum = 1, BawuTeamList = { role } }
            }
        }.ToByteArray();
    }
}
