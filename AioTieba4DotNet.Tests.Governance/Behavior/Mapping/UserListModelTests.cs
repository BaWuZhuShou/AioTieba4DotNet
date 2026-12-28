#nullable enable
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Mutes = UserMuteQueryResIdl.Types.DataRes;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class UserListModelTests
{
    [TestMethod]
    public void IncompleteRankRowsAreSkippedAndNamesDecoded()
    {
        const string member = """
            <tr class="drl_list_item"><td>1</td><td> <a class="drl_item_vip">山 &amp; 海</a> </td>
            <td><i class="bg_lv13"></i></td><td><b>417</b></td></tr>
            """;
        const string self = """
            <tr class="drl_list_item_self"><td>2</td><td>&#x8336;</td><td class="level"><i class="bg_lv7"></i></td><td>89</td></tr>
            """;
        const string incomplete = """
            <tr class="drl_list_item"><td>3</td><td>缺经验列</td><td><i class="bg_lv4"></i></td></tr>
            """;

        var empty = RankUsersMapper.FromHtml("");
        var validUsers = RankUsersMapper.FromHtml($"<table>{member}{self}</table>");
        var filteredUsers = RankUsersMapper.FromHtml($"<table>{incomplete}{self}</table>");

        Assert.IsEmpty(empty);
        Assert.AreEqual((1, 1, false, false),
            (empty.Page.CurrentPage, empty.Page.TotalPage, empty.Page.HasMore, empty.Page.HasPrevious));
        Assert.HasCount(2, validUsers);
        var first = validUsers[0];
        Assert.AreEqual(("山 & 海", 13, 417, true), (first.UserName, first.Level, first.Exp, first.IsVip));
        Assert.HasCount(1, filteredUsers);
        foreach (var user in new[] { validUsers[1], filteredUsers[0] })
            Assert.AreEqual(("茶", 7, 89, false), (user.UserName, user.Level, user.Exp, user.IsVip));
    }

    [TestMethod]
    public void RankRowsKeepValidNumbersWhenTheOtherNumberIsInvalid()
    {
        var users = RankUsersMapper.FromHtml("""
            <table>
             <tr class="drl_list_item"><td>1</td><td>甲</td><td>未知</td><td>38</td></tr>
             <tr class="drl_list_item"><td>2</td><td>缺列</td><td>等级</td></tr>
             <tr class="drl_list_item"><td>3</td><td>乙</td><td><i class="bg_lv5"></i></td><td>--</td></tr>
            </table>
            """);

        Assert.HasCount(2, users);
        Assert.AreEqual(("甲", 0, 38), (users[0].UserName, users[0].Level, users[0].Exp));
        Assert.AreEqual(("乙", 5, 0), (users[1].UserName, users[1].Level, users[1].Exp));
    }

    [TestMethod]
    [DataRow("{&quot;total_num&quot;:5}", 1, 5, true, false)]
    [DataRow("""{"cur_page":3}""", 3, 3, false, true)]
    [DataRow("""{"cur_page":0}""", 0, 1, true, false)]
    [DataRow("""{"cur_page":2,"total_num":0}""", 2, 0, false, true)]
    public void RankPagerDefaultsOnlyMissingNumbers(string data, int current, int total, bool more, bool previous)
    {
        var page = RankUsersMapper.FromHtml($"""<ul class="p_rank_pager" data-field='{data}'></ul>""").Page;

        Assert.AreEqual((current, total, more, previous),
            (page.CurrentPage, page.TotalPage, page.HasMore, page.HasPrevious));
    }

    [TestMethod]
    public void MalformedRankPagerIsNotTreatedAsMissing()
    {
        Assert.ThrowsExactly<JsonReaderException>(() =>
            RankUsersMapper.FromHtml("""<ul class="p_rank_pager" data-field='{"cur_page":}'></ul>"""));
    }

    [TestMethod]
    public void MissingPermissionsDoNotBlockOtherActions()
    {
        var users = BlacklistUsersMapper.FromTbData(JObject.Parse("""
            {"user_perm_list":[
              {"id":11,"name":"甲","name_show":"访客","portrait":"face?small"},
              {"id":12,"perm_list":{}},
              {"id":13,"perm_list":{"follow":1}},
              {"id":14,"perm_list":{"interact":1}},
              {"id":15,"perm_list":{"chat":1}},
              {"id":16,"perm_list":{"follow":2,"interact":2,"chat":2}}
            ]}
            """));

        Assert.AreEqual(("甲", "访客", "face"), (users[0].UserName, users[0].ShowName, users[0].Portrait));
        (long, bool, bool, bool)[] expected =
        [
            (11, false, false, false), (12, false, false, false), (13, true, false, false),
            (14, false, true, false), (15, false, false, true), (16, false, false, false)
        ];
        CollectionAssert.AreEqual(expected,
            users.Select(user => (user.UserId, user.BlockFollow, user.BlockInteract, user.BlockChat)).ToArray());
    }

    [TestMethod]
    public void LegacyMuteWithoutPageKeepsItsExpiryAndDefaultsNavigationToZero()
    {
        var data = new Mutes
        {
            MuteUser =
            {
                new Mutes.Types.MuteUser
                {
                    UserId = 37, UserName = "作者", NameShow = "昵称", Portrait = "pic?x", MuteTime = 714
                }
            }
        };

        var users = BlacklistOldUsersMapper.FromTbData(Mutes.Parser.ParseFrom(data.ToByteArray()));

        var user = users.Single();
        Assert.AreEqual((37L, "作者", "昵称", "pic", 714),
            (user.UserId, user.UserName, user.NickNameOld, user.Portrait, user.UntilTime));
        Assert.AreEqual((0, false, false), (users.Page.CurrentPage, users.Page.HasMore, users.Page.HasPrevious));
    }

    [TestMethod]
    [DataRow(1, 0, true, false)]
    [DataRow(0, 1, false, true)]
    public void LegacyPageUsesSeparateNavigationFlags(int hasMore, int hasPrev, bool more, bool previous)
    {
        var data = new Mutes { Page = new Page { CurrentPage = 4, HasMore = hasMore, HasPrev = hasPrev } };

        var page = BlacklistOldUsersMapper.FromTbData(Mutes.Parser.ParseFrom(data.ToByteArray())).Page;

        Assert.AreEqual((4, more, previous), (page.CurrentPage, page.HasMore, page.HasPrevious));
    }
}
