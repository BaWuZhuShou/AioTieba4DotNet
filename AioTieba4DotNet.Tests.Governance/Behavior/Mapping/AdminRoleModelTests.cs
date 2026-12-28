#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Admins;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Team = GetBawuInfoResIdl.Types.DataRes.Types.BawuTeam;
using Role = GetBawuInfoResIdl.Types.DataRes.Types.BawuTeam.Types.BawuRoleDes;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class AdminRoleModelTests
{
    [TestMethod]
    [DataRow("category_thread", 2, BawuPermType.RecoverAppeal)]
    [DataRow("category_thread", 3, BawuPermType.Recover)]
    [DataRow("category_user", 4, BawuPermType.Unblock)]
    [DataRow("category_user", 5, BawuPermType.UnblockAppeal)]
    [DataRow("category_user", 9, BawuPermType.None)]
    public void EachEnabledPermissionGrantsOnlyItsOwnFlag(string category, int code, BawuPermType expected)
    {
        var data = JObject.Parse($$$"""
            {"perm_setting":{"{{{category}}}":[{"perm":{{{code}}},"switch":true}]}}
            """);

        Assert.AreEqual(expected, BawuPermMapper.FromTbData(data).Permissions);
    }

    [TestMethod]
    [DataRow("""{"perm":4,"switch":"0"}""", BawuPermType.None)]
    [DataRow("""{"perm":4,"switch":" 0 "}""", BawuPermType.Unblock)]
    [DataRow("""{"perm":4,"switch":"  "}""", BawuPermType.None)]
    [DataRow("""{"perm":4,"switch":"false"}""", BawuPermType.Unblock)]
    [DataRow("""{"perm":4,"switch":0}""", BawuPermType.None)]
    [DataRow("""{"perm":4,"switch":-1}""", BawuPermType.Unblock)]
    [DataRow("""{"perm":4,"switch":false}""", BawuPermType.None)]
    [DataRow("""{"perm":4,"switch":null}""", BawuPermType.None)]
    [DataRow("""{"perm":4}""", BawuPermType.None)]
    [DataRow("""{"switch":true}""", BawuPermType.None)]
    public void SwitchValuesKeepTheirWireTypeSemantics(string entry, BawuPermType expected)
    {
        var data = JObject.Parse($$$"""{"perm_setting":{"category_user":[{{{entry}}}]}}""");

        Assert.AreEqual(expected, BawuPermMapper.FromTbData(data).Permissions);
    }

    [TestMethod]
    public void OnlyEnabledEntriesInSupportedArraysRequireNumericPermissions()
    {
        var data = JObject.Parse("""
            {"perm_setting":{
              "category_user":[null,5,{"perm":"bad","switch":false},{"perm":"5","switch":1}],
              "category_thread":{"perm":2,"switch":true},
              "other":[{"perm":4,"switch":true}]}}
            """);

        Assert.AreEqual(BawuPermType.UnblockAppeal, BawuPermMapper.FromTbData(data).Permissions);
        var invalid = JObject.Parse("""{"perm_setting":{"category_user":[{"perm":"bad","switch":1}]}}""");
        Assert.ThrowsExactly<FormatException>(() => BawuPermMapper.FromTbData(invalid));
        var explicitNull = JObject.Parse("""{"perm_setting":{"category_user":[{"perm":null,"switch":1}]}}""");
        Assert.ThrowsExactly<InvalidCastException>(() => BawuPermMapper.FromTbData(explicitNull));
    }

    [TestMethod]
    public void MissingTeamAndEmptyRosterHaveNoMembers()
    {
        var absent = ReadTeam(new GetBawuInfoResIdl.Types.DataRes());
        var empty = ReadTeam(new GetBawuInfoResIdl.Types.DataRes { BawuTeamInfo = new Team() });

        Assert.IsEmpty(absent.All);
        Assert.IsEmpty(absent.Admins);
        Assert.IsEmpty(empty.All);
        Assert.IsEmpty(empty.Managers);
    }

    [TestMethod]
    public void TeamGroupsKnownRolesInDisplayOrderWithoutDeduplicatingSharedUsers()
    {
        var admins = Member("吧主", 11);
        admins.RoleInfo.Add(new Role.Types.BawuRoleInfoPub
        {
            UserId = 2, UserName = "甲", NameShow = "昵称", Portrait = "tb.2", UserLevel = 15
        });
        var managers = new Role { RoleName = "小吧主" };
        managers.RoleInfo.Add(new Role.Types.BawuRoleInfoPub
        {
            UserId = 2, UserName = "乙", NameShow = "小乙", Portrait = "tb.22", UserLevel = 8
        });
        var team = new Team
        {
            BawuTeamList =
            {
                Member("图片小编", 4), Member("语音小编", 13), Member("视频小编", 5),
                Member("广播小编", 6), Member("吧刊小编", 8), Member("吧刊主编", 7),
                Member("第四吧主", 10), Member("职业吧主", 9), Member("未知角色", 99),
                managers, admins
            }
        };

        var info = ReadTeam(new GetBawuInfoResIdl.Types.DataRes { BawuTeamInfo = team });

        long[] ordered = [11, 2, 2, 13, 4, 5, 6, 7, 8, 9, 10];
        CollectionAssert.AreEqual(ordered, info.All.Select(user => user.UserId).ToArray());
        Assert.HasCount(2, info.Admins);
        Assert.AreEqual(11L, info.Admins[0].UserId);
        Assert.AreEqual("成员", info.Admins[0].ShowName);
        var admin = (2L, "甲", "昵称", "tb.2", 15);
        var manager = (2L, "乙", "小乙", "tb.22", 8);
        Assert.AreEqual(admin, Profile(info.Admins[1]));
        Assert.AreEqual(manager, Profile(info.Managers.Single()));
        Assert.AreEqual(admin, Profile(info.All[1]));
        Assert.AreEqual(manager, Profile(info.All[2]));
        Assert.AreEqual("甲", info.Admins[1].LogName);
        Assert.AreEqual("昵称", info.Admins[1].NickName);
        Assert.AreEqual("昵称", info.Admins[1].ShowName);
        Assert.AreEqual(13L, info.VoiceEditors.Single().UserId);
        Assert.AreEqual(4L, info.ImageEditors.Single().UserId);
        Assert.AreEqual(5L, info.VideoEditors.Single().UserId);
        Assert.AreEqual(6L, info.BroadcastEditors.Single().UserId);
        Assert.AreEqual(7L, info.JournalChiefEditors.Single().UserId);
        Assert.AreEqual(8L, info.JournalEditors.Single().UserId);
        Assert.AreEqual(9L, info.ProfessAdmins.Single().UserId);
        Assert.AreEqual(10L, info.FourthAdmins.Single().UserId);

        static (long, string, string, string, int) Profile(BawuUser user) =>
            (user.UserId, user.UserName, user.NickNameNew, user.Portrait, user.Level);

        static Role Member(string role, long id) => new()
        {
            RoleName = role, RoleInfo = { new Role.Types.BawuRoleInfoPub { UserId = id, UserName = "成员" } }
        };
    }

    [TestMethod]
    public void DuplicateRoleNamesAreRejected()
    {
        var data = new GetBawuInfoResIdl.Types.DataRes
        {
            BawuTeamInfo = new Team
            {
                BawuTeamList = { new Role { RoleName = "吧主" }, new Role { RoleName = "吧主" } }
            }
        };

        Assert.ThrowsExactly<ArgumentException>(() => ReadTeam(data));
    }

    [TestMethod]
    public void TeamLogNameFallsBackToNicknameWithPortraitThenIdWithoutChangingIdentity()
    {
        var member = new BawuUser { UserId = 31, NickNameNew = "小甲", Portrait = "tb.1" };
        var anonymous = new BawuUser { UserId = 31 };

        Assert.AreEqual("小甲/tb.1", member.LogName);
        Assert.AreEqual("31", anonymous.LogName);
        Assert.AreEqual(member, anonymous);
        Assert.AreEqual(member.GetHashCode(), anonymous.GetHashCode());
        Assert.AreNotEqual(anonymous, new BawuUser { UserId = 32 });
        Assert.IsFalse(member.Equals(null));
    }

    [TestMethod]
    public void BlacklistSkipsMissingNamesInvalidIdsAndMissingLinksButKeepsUnknownPortraits()
    {
        var users = BawuBlacklistUsersMapper.FromTbData("""
            <div class="breadcrumbs"><em>25</em></div>
            <table>
              <tr><td class="left_cell"><a href="/home?id=x" data-user-name=" " data-user-id="1">?</a></td></tr>
              <tr><td class="left_cell"><a href="/home?id=y" data-user-name="乙" data-user-id="bad">乙</a></td></tr>
              <tr><td class="left_cell"><a data-user-name="丙" data-user-id="3">丙</a></td></tr>
              <tr><td class="left_cell"><a href="/home?id=tb.4&amp;p=1#/" data-user-name=" 甲&amp;乙  丁 " data-user-id="4">丁</a></td></tr>
              <tr><td class="left_cell"><a href="/home" data-user-name="戊" data-user-id="5">戊</a></td></tr>
            </table>
            <div class="tbui_pagination"><li class="active">2</li>(3)</div>
            """);

        Assert.HasCount(2, users);
        Assert.AreEqual((4L, "甲&乙 丁", "tb.4"), (users[0].UserId, users[0].LogName, users[0].Portrait));
        Assert.AreEqual((5L, "戊", ""), (users[1].UserId, users[1].UserName, users[1].Portrait));
        Assert.AreEqual((2, 3, 25, true, true), (users.Page.CurrentPage, users.Page.TotalPage, users.Page.TotalCount,
            users.HasMore, users.Page.HasPrevious));
    }

    [TestMethod]
    public void BlacklistLogNameFallsBackToPortraitThenIdWithoutChangingIdentity()
    {
        var known = new BawuBlacklistUser { UserId = 21, Portrait = "tb.21" };
        var anonymous = new BawuBlacklistUser { UserId = 21 };

        Assert.AreEqual("tb.21", known.LogName);
        Assert.AreEqual("21", anonymous.LogName);
        Assert.AreEqual(known, anonymous);
        Assert.AreEqual(known.GetHashCode(), anonymous.GetHashCode());
        Assert.AreNotEqual(anonymous, new BawuBlacklistUser { UserId = 22 });
        Assert.IsFalse(known.Equals(null));
    }

    [TestMethod]
    public void BlacklistRequiresPageMetadata()
    {
        var error = Assert.ThrowsExactly<ArgumentNullException>(() => new BawuBlacklistUsers([], null!));

        Assert.AreEqual("page", error.ParamName);
    }

    private static BawuInfo ReadTeam(GetBawuInfoResIdl.Types.DataRes data) =>
        BawuInfoMapper.FromTbData(GetBawuInfoResIdl.Types.DataRes.Parser.ParseFrom(data.ToByteArray()));
}
