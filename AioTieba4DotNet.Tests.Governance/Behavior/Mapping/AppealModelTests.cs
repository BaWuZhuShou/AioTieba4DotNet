#nullable enable
using System;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Admins;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class AppealModelTests
{
    [TestMethod]
    public void AppealDisplayUsesNicknameThenUser()
    {
        Assert.AreEqual("昵称", new Appeal { NickName = "昵称", UserName = "账号" }.ShowName);
        Assert.AreEqual("账号", new Appeal { UserName = "账号" }.ShowName);
    }

    [TestMethod]
    public void AppealsPreserveDistinctReasonsTimesAndUsersInListOrder()
    {
        var appeals = AppealsMapper.FromTbData(JObject.Parse("""
            {"data":{"appeal_list":[
              {"user":{"id":6200000001,"name":"甲","name_show":"小甲","portrait":"tb.7?size=80"},
               "appeal_id":"5400000002","appeal_reason":"误封","appeal_time":1800000000,
               "punish_reason":"重复回复","punish_start_time":"1799999900","punish_day_num":3,"operate_man":"乙"},
              null, "skip", {"user":{"name":"丙","portrait":"tb.8"},"appeal_id":715}
            ]}}
            """));

        Assert.HasCount(2, appeals);
        var first = appeals[0];
        Assert.AreEqual((6200000001L, "甲", "小甲", "tb.7"),
            (first.UserId, first.UserName, first.ShowName, first.Portrait));
        Assert.AreEqual((5400000002L, "误封", 1800000000L),
            (first.AppealId, first.AppealReason, first.AppealTime));
        Assert.AreEqual(("重复回复", 1799999900L, 3, "乙"),
            (first.PunishReason, first.PunishTime, first.PunishDay, first.OperatorName));
        Assert.AreEqual((715L, "丙", "tb.8"), (appeals[1].AppealId, appeals[1].ShowName, appeals[1].Portrait));
    }

    [TestMethod]
    public void MissingUsersAndUnparseableAppealFieldsKeepTheRowWithDefaults()
    {
        var appeals = AppealsMapper.FromTbData(JObject.Parse("""
            {"data":{"appeal_list":[
              {"appeal_id":"bad","appeal_time":"late","punish_start_time":"unknown"},
              {"user":{"portrait":null,"name":null,"name_show":null},
               "appeal_reason":null,"punish_reason":null,"operate_man":null}
            ]}}
            """));

        Assert.HasCount(2, appeals);
        foreach (var appeal in appeals)
        {
            Assert.AreEqual((0L, "", "", "", ""),
                (appeal.UserId, appeal.UserName, appeal.NickName, appeal.ShowName, appeal.Portrait));
            Assert.AreEqual((0L, 0L, 0L, 0),
                (appeal.AppealId, appeal.AppealTime, appeal.PunishTime, appeal.PunishDay));
            Assert.AreEqual(("", "", ""), (appeal.AppealReason, appeal.PunishReason, appeal.OperatorName));
        }
    }

    [TestMethod]
    [DataRow("""{"user":{"id":"bad"}}""")]
    [DataRow("""{"punish_day_num":"bad"}""")]
    public void InvalidUserIdOrPunishmentLengthFailsConversion(string item)
    {
        var data = JObject.Parse($$$"""{"data":{"appeal_list":[{{{item}}}]}}""");

        Assert.ThrowsExactly<FormatException>(() => AppealsMapper.FromTbData(data));
    }

    [TestMethod]
    [DataRow("""{"user":{"id":null}}""")]
    [DataRow("""{"punish_day_num":null}""")]
    public void ExplicitNullNumbersDoNotUseMissingFieldDefaults(string item)
    {
        var data = JObject.Parse($$$"""{"data":{"appeal_list":[{{{item}}}]}}""");

        Assert.ThrowsExactly<InvalidCastException>(() => AppealsMapper.FromTbData(data));
    }

    [TestMethod]
    [DataRow("""{"has_more":true}""", true)]
    [DataRow("""{"has_more":false}""", false)]
    [DataRow("""{"has_more":2}""", true)]
    [DataRow("""{"has_more":0}""", false)]
    [DataRow("""{"has_more":"1"}""", false)]
    [DataRow("""{"has_more":null}""", false)]
    [DataRow("""{"has_more":1.5}""", false)]
    [DataRow("{}", false)]
    public void OnlyBooleanAndIntegerHasMoreIndicateAnotherAppealPage(string payload, bool more)
    {
        var appeals = AppealsMapper.FromTbData(new JObject { ["data"] = JObject.Parse(payload) });

        Assert.IsEmpty(appeals);
        Assert.AreEqual(more, appeals.HasMore);
    }

    [TestMethod]
    public void MissingDataReturnsEmptyListsWithoutPagination()
    {
        var appeals = AppealsMapper.FromTbData(new JObject());
        var blocks = BlocksMapper.FromTbData(new JObject());

        Assert.IsEmpty(appeals);
        Assert.IsFalse(appeals.HasMore);
        Assert.IsEmpty(blocks);
        Assert.AreEqual((0, 0, 0, 0, false, false), (blocks.Page.CurrentPage, blocks.Page.TotalPage,
            blocks.Page.PageSize, blocks.Page.TotalCount, blocks.Page.HasPrevious, blocks.HasMore));
    }

    [TestMethod]
    public void BlockListReadsEmbeddedAttributesAndPageTotals()
    {
        var blocks = BlocksMapper.FromTbData(JObject.Parse("""
            {"data":{"page":{"pn":3,"size":20,"total_page":4,"total_count":68,"have_next":true},
              "content":"<li><a attr-uid='71' attr-un='甲&amp;乙' attr-nn='小甲' attr-blockday='7'>甲</a></li><li><a attr-uid='72' attr-un='丙' attr-nn='' attr-blockday='1'>丙</a></li>"}}
            """));

        Assert.HasCount(2, blocks);
        var first = blocks[0];
        Assert.AreEqual((71L, "甲&amp;乙", "小甲", "小甲", 7),
            (first.UserId, first.UserName, first.NickName, first.ShowName, first.Day));
        Assert.AreEqual((72L, "丙", 1), (blocks[1].UserId, blocks[1].ShowName, blocks[1].Day));
        Assert.AreEqual((3, 4, 20, 68, true, true), (blocks.Page.CurrentPage, blocks.Page.TotalPage,
            blocks.Page.PageSize, blocks.Page.TotalCount, blocks.Page.HasPrevious, blocks.HasMore));
    }

    [TestMethod]
    [DataRow("""{"have_next":false}""", false)]
    [DataRow("""{"have_next":2}""", true)]
    [DataRow("""{"have_next":0}""", false)]
    [DataRow("""{"have_next":"1"}""", false)]
    [DataRow("""{"have_next":null}""", false)]
    [DataRow("{}", false)]
    public void BlockPagingUsesHaveNextEvenWhenTotalPagesAreUnknown(string page, bool more)
    {
        var blocks = BlocksMapper.FromTbData(new JObject { ["data"] = new JObject { ["page"] = JObject.Parse(page) } });

        Assert.AreEqual(more, blocks.HasMore);
        Assert.IsFalse(blocks.Page.HasPrevious);
    }

    [TestMethod]
    public void BlockIdentityDependsOnUserIdAcrossDifferentPenalties()
    {
        var first = new Block { UserId = 17, UserName = "甲", Day = 1 };
        var later = new Block { UserId = 17, UserName = "乙", Day = 7 };

        Assert.AreEqual(first, later);
        Assert.AreEqual(first.GetHashCode(), later.GetHashCode());
        Assert.AreNotEqual(first, new Block { UserId = 18, UserName = "甲", Day = 1 });
        Assert.IsFalse(first.Equals(null));
    }

    [TestMethod]
    public void BlocksRequirePageMetadata()
    {
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new Blocks([], null!)).ParamName);
    }
}
