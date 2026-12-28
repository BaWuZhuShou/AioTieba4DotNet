#nullable enable
using System;
using System.Collections.Specialized;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Models.Admins;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Admins;

[TestClass]
public sealed class AdminActionRequestTests
{
    private const string Forum = "合成吧";
    private const string AddRole = "/mo/q/bawuteamadd";
    private const string RemoveRole = "/mo/q/bawuteamclear";
    private const string AddBlack = "/bawu2/platform/addBlack";
    private const string RemoveBlack = "/bawu2/platform/cancelBlack";
    private const string Permission = "/mo/q/setAuthToolPerm";
    private const string Unblock = "/mo/q/bawublockclear";
    private const string Appeal = "/mo/q/multiAppealhandle";
    private const string WebSuccess = """{"no":0}""";
    private const string Denied = """
        {"no":403,"error":"拒绝操作","error_code":409,"error_msg":"角色冲突","errno":423,"errmsg":"名单锁定"}
        """;

    [TestMethod]
    public async Task RejectedAdminWriteDoesNotSend()
    {
        using var http = new ControlledHttpHandler((_, _) => Task.FromResult(JsonResponse(WebSuccess)));
        using var client = new HttpClient(http, false);
        using var session = new TiebaClientSession(new TiebaOptions(), client);
        var admins = new AdminModule(AdminTestFixture.CreateProtocol(session));

        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => admins.AddBawuAsync(Forum, "甲", BawuType.Manager));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => admins.DelBawuAsync(Forum, "p", BawuType.Manager));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => admins.SetBawuPermAsync(Forum, "p", BawuPermType.All));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.AddBawuBlacklistAsync(Forum, 7));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.DelBawuBlacklistAsync(Forum, 7));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.BlockAsync(Forum, "p"));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.UnblockAsync(Forum, 7));
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => admins.HandleUnblockAppealsAsync(Forum, [9]));

        var writesAfterAuthFailure = http.SendCount;
        Assert.AreEqual(0, writesAfterAuthFailure);
    }

    [TestMethod]
    [DataRow(BawuType.Manager, "assist")]
    [DataRow(BawuType.ImageEditor, "picadmin")]
    [DataRow(BawuType.VoiceEditor, "voiceadmin")]
    public async Task RoleRemovalUsesPortraitWithoutTbsAndAdditionUsesNameWithTbs(BawuType role, string wire)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid(Forum, 101);
        ExpectForm(transport, RemoveRole, SuccessBody, form =>
        {
            Assert.AreEqual("101", form["fid"]);
            Assert.AreEqual("-", form["fn"]);
            Assert.AreEqual("-", form["team_un"]);
            Assert.AreEqual("portrait-7", form["team_uid"]);
            Assert.AreEqual(wire, form["bawu_type"]);
            Assert.IsNull(form["tbs"]);
        });
        transport.ExpectJson(LoginPath, LoginBody);
        ExpectForm(transport, AddRole, WebSuccess, form =>
        {
            Assert.AreEqual("101", form["fid"]);
            Assert.AreEqual("-", form["fn"]);
            Assert.AreEqual("甲 + 乙", form["team_un"]);
            Assert.AreEqual(wire, form["type"]);
            Assert.AreEqual("fixture-tbs", form["tbs"]);
        });

        Assert.IsTrue(await client.Admins.DelBawuAsync(Forum, "portrait-7", role));
        Assert.IsTrue(await client.Admins.AddBawuAsync(Forum, "甲 + 乙", role));
        transport.AssertComplete(FidPath, RemoveRole, LoginPath, AddRole);
    }

    [TestMethod]
    [DataRow("assist", BawuType.Manager)]
    [DataRow("picadmin", BawuType.ImageEditor)]
    [DataRow("voiceadmin", BawuType.VoiceEditor)]
    public void RecognizedRoleNamesDecodeToAssignedRole(string wire, BawuType expected)
    {
        Assert.IsTrue(BawuTypeWireMapper.TryFromWireValue(wire, out var actual));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public async Task UnknownRolesAreRejectedBeforeLookupAndCannotBeEncoded()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        const BawuType unknown = (BawuType)99;
        var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => client.Admins.AddBawuAsync(Forum, "甲", unknown));
        Assert.AreEqual("bawuType", error.ParamName);
        transport.AssertComplete();

        var encoding = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BawuTypeWireMapper.ToWireValue(unknown));
        Assert.AreEqual(unknown, encoding.ActualValue);
        Assert.IsFalse(BawuTypeWireMapper.TryFromWireValue("moderator", out _));
    }

    [TestMethod]
    [DataRow(false, AddBlack, "user_id")]
    [DataRow(true, RemoveBlack, "list[]")]
    public async Task BlacklistUsesForumNameAndOperationSpecificId(bool remove, string path, string idField)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        ExpectForm(transport, path, """{"errno":0}""", form =>
        {
            Assert.AreEqual(4, form.Count);
            Assert.AreEqual(Forum, form["word"]);
            Assert.AreEqual("utf-8", form["ie"]);
            Assert.AreEqual("9876543210", form[idField]);
            Assert.AreEqual("fixture-tbs", form["tbs"]);
        }, "http");

        var success = remove
            ? await client.Admins.DelBawuBlacklistAsync(Forum, 9876543210)
            : await client.Admins.AddBawuBlacklistAsync(Forum, 9876543210);

        Assert.IsTrue(success);
        transport.AssertComplete(LoginPath, path);
    }

    [TestMethod]
    public async Task PermissionBitsKeepBothCategoriesAndOrderWithoutTbs()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectFid(Forum, 101);
        ExpectForm(transport, Permission, WebSuccess, form =>
        {
            Assert.AreEqual("101", form["forum_id"]);
            Assert.AreEqual("portrait-7", form["auth_user_portrait"]);
            Assert.IsNull(form["tbs"]);
            var settings = JArray.Parse(form["perm_setting"]!);
            var expected = JArray.Parse("""
                [{"perm":4,"switch":0},{"perm":5,"switch":1},{"perm":3,"switch":1},{"perm":2,"switch":0}]
                """);
            Assert.IsTrue(JToken.DeepEquals(expected, settings), settings.ToString());
        });

        Assert.IsTrue(await client.Admins.SetBawuPermAsync(Forum, "portrait-7",
            BawuPermType.UnblockAppeal | BawuPermType.Recover));

        transport.AssertComplete(FidPath, Permission);
    }

    [TestMethod]
    [DataRow(null, "1", "0", "")]
    [DataRow(3, "3", "0", "重复发帖")]
    [DataRow(10, "10", "0", "重复发帖")]
    [DataRow(30, "30", "1", "重复发帖")]
    public async Task BlockDurationControlsLoopFlagAndUnblockTargetsNumericId(
        int? days, string expectedDays, string loop, string reason)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid(Forum, 101);
        ExpectForm(transport, BlockPath, SuccessBody, form =>
        {
            Assert.AreEqual("101", form["fid"]);
            Assert.AreEqual("portrait-7", form["portrait"]);
            Assert.AreEqual(expectedDays, form["day"]);
            Assert.AreEqual(loop, form["is_loop_ban"]);
            Assert.AreEqual(reason, form["reason"]);
            Assert.AreEqual("fixture-tbs", form["tbs"]);
        }, "http");
        ExpectForm(transport, Unblock, WebSuccess, form =>
        {
            Assert.AreEqual("101", form["fid"]);
            Assert.AreEqual("9876543210", form["block_uid"]);
            Assert.AreEqual("fixture-tbs", form["tbs"]);
        });

        var blocked = days.HasValue
            ? await client.Admins.BlockAsync(Forum, "portrait-7", days.Value, "重复发帖")
            : await client.Admins.BlockAsync(Forum, "portrait-7");
        Assert.IsTrue(blocked);
        Assert.IsTrue(await client.Admins.UnblockAsync(Forum, 9876543210));
        transport.AssertComplete(LoginPath, FidPath, BlockPath, Unblock);
    }

    [TestMethod]
    [DataRow(false, "1")]
    [DataRow(true, "2")]
    public async Task AppealDecisionKeepsCallerOrderAndDuplicates(bool refuse, string status)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid(Forum, 101);
        ExpectForm(transport, Appeal, WebSuccess, form =>
        {
            Assert.AreEqual("101", form["fid"]);
            Assert.AreEqual("908", form["appeal_list[0]"]);
            Assert.AreEqual("305", form["appeal_list[1]"]);
            Assert.AreEqual("908", form["appeal_list[2]"]);
            Assert.AreEqual("_", form["refuse_reason"]);
            Assert.AreEqual(status, form["status"]);
            Assert.AreEqual("fixture-tbs", form["tbs"]);
        });

        var success = refuse
            ? await client.Admins.HandleUnblockAppealsAsync(Forum, [908, 305, 908], refuse: true)
            : await client.Admins.HandleUnblockAppealsAsync(Forum, [908, 305, 908]);

        Assert.IsTrue(success);
        transport.AssertComplete(LoginPath, FidPath, Appeal);
    }

    [TestMethod]
    public async Task ServerRefusalsPreserveEachErrorFamilyAndNeverReplay()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var admins = client.Admins;
        transport.ExpectFid(Forum, 101);
        transport.ExpectJson(RemoveRole, Denied);
        transport.ExpectJson(Permission, Denied);
        transport.ExpectJson(LoginPath, LoginBody);
        foreach (var path in new[] { AddRole, AddBlack, RemoveBlack, BlockPath, Unblock, Appeal })
            transport.ExpectJson(path, Denied);

        await Rejected(() => admins.DelBawuAsync(Forum, "p", BawuType.Manager), 409, "角色冲突");
        await Rejected(() => admins.SetBawuPermAsync(Forum, "p", BawuPermType.None), 403, "拒绝操作");
        await Rejected(() => admins.AddBawuAsync(Forum, "甲", BawuType.Manager), 403, "拒绝操作");
        await Rejected(() => admins.AddBawuBlacklistAsync(Forum, 7), 423, "名单锁定");
        await Rejected(() => admins.DelBawuBlacklistAsync(Forum, 7), 423, "名单锁定");
        await Rejected(() => admins.BlockAsync(Forum, "p"), 409, "角色冲突");
        await Rejected(() => admins.UnblockAsync(Forum, 7), 403, "拒绝操作");
        await Rejected(() => admins.HandleUnblockAppealsAsync(Forum, [9]), 403, "拒绝操作");
        transport.AssertComplete(FidPath, RemoveRole, Permission, LoginPath, AddRole, AddBlack, RemoveBlack,
            BlockPath, Unblock, Appeal);

        static async Task Rejected(Func<Task> call, int code, string message)
        {
            var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(call);
            Assert.AreEqual(code, error.Code);
            Assert.Contains(message, error.Message);
        }
    }

    [TestMethod]
    public async Task InvalidIdsAndPreCancellationStopBeforeLoginOrLookup()
    {
        using var transport = new ForumLookupTestTransport();
        using var session = new TiebaClientSession(new TiebaOptions(), transport.CreateClient("validation"));
        var protocol = AdminTestFixture.CreateProtocol(session);
        var admins = new AdminModule(protocol);

        var forum = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => protocol.UnblockAsync(0UL, 7));
        Assert.AreEqual("fid", forum.ParamName);
        var user = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => admins.AddBawuBlacklistAsync(Forum, 0));
        Assert.AreEqual("userId", user.ParamName);
        var missing = await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => admins.HandleUnblockAppealsAsync(Forum, null!));
        Assert.AreEqual("appealIds", missing.ParamName);
        var empty = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => admins.HandleUnblockAppealsAsync(Forum, []));
        Assert.AreEqual("appealIds", empty.ParamName);
        var invalid = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => admins.HandleUnblockAppealsAsync(Forum, [9, 0]));
        Assert.AreEqual("appealIds", invalid.ParamName);
        var token = new CancellationToken(true);
        var canceled = await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => admins.HandleUnblockAppealsAsync("", [], cancellationToken: token));
        Assert.AreEqual(token, canceled.CancellationToken);
        transport.AssertComplete();
    }

    private static void ExpectForm(ForumLookupTestTransport transport, string path, string response,
        Action<NameValueCollection> inspect, string scheme = "https")
    {
        transport.Expect(path, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual(scheme, request.RequestUri!.Scheme);
            inspect(HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(ct)));
            return JsonResponse(response);
        });
    }
}
