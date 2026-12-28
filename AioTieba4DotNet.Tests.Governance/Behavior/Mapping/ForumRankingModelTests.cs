#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Forums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class ForumRankingModelTests
{
    [TestMethod]
    public void RankRowsSkipShortEntriesAndRecognizeBothVacancyMarkers()
    {
        var ranking = RankForumsMapper.FromHtml("""
            <table>
             <tr class="j_rank_row"><td>1</td><td> <a>山 &amp; 海</a> </td><td>82</td><td>251</td><td>在任</td></tr>
             <tr class="j_rank_row"><td>2</td><td>无效</td><td>30</td><td>40</td></tr>
             <tr class="j_rank_row"><td>3</td><td>茶</td><td>--</td><td>26</td><td class="NO_BAWU"></td></tr>
             <tr class="j_rank_row"><td>4</td><td>水</td><td>7</td><td>?</td><td><i class="no_bawu"></i></td></tr>
            </table>
            <div class="pagination"><span>3</span></div>
            """);

        Assert.HasCount(3, ranking);
        AssertRank(ranking[0], "山 & 海", 82, 251, true);
        AssertRank(ranking[1], "茶", 0, 26, false);
        AssertRank(ranking[2], "水", 7, 0, false);
        Assert.AreEqual((3, 3, false, true),
            (ranking.Page.CurrentPage, ranking.Page.TotalPage, ranking.HasMore, ranking.Page.HasPrevious));

        static void AssertRank(RankForum row, string name, int signs, int members, bool managed) =>
            Assert.AreEqual((name, signs, members, managed), (row.Fname, row.SignNum, row.MemberNum, row.HasBaWu));
    }

    [TestMethod]
    [DataRow("", 1, 1, false, false)]
    [DataRow("""<div class="tbui_pagination">(7)</div>""", 1, 7, true, false)]
    [DataRow("""<div class="tbui_pagination"><li class="active">4</li></div>""", 4, 4, false, true)]
    public void IncompleteMemberPaginationKeepsKnownPageNumbers(string html, int current, int total, bool more, bool previous)
    {
        var members = MemberUsersMapper.FromHtml("""
            <div class="name_wrap"><a title=" 甲&amp;乙 " href="/home?id=tb.22&amp;pn=3">甲</a>
              <span class="level_99999999999"></span></div>
            """ + html);

        var member = members.Single();
        Assert.AreEqual(("甲&乙", "tb.22", 0), (member.UserName, member.Portrait, member.Level));
        Assert.AreEqual((current, total, more, previous),
            (members.Page.CurrentPage, members.Page.TotalPage, members.HasMore, members.Page.HasPrevious));
    }

    [TestMethod]
    public void RankedAndMemberListsRequirePageMetadata()
    {
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new RankForums([], null!)).ParamName);
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new MemberUsers([], null!)).ParamName);
    }

    [TestMethod]
    public void AllEightStatisticSeriesKeepTheirOwnMetric()
    {
        var stats = ForumStatisticsMapper.FromTbData(JArray.Parse("""
            [
              {"group":[{},{"values":[{"value":532}]}]},
              {"group":[{},{"values":[{"value":53}]}]},
              {"group":[{},{"values":[{"value":12}]}]},
              {"group":[{},{"values":[{"value":213}]}]},
              {"group":[{},{"values":[{"value":39}]}]},
              {"group":[{},{"values":[{"value":82}]}]},
              {"group":[{},{"values":[{"value":4}]}]},
              {"group":[{},{"values":[{"value":3}]}]}
            ]
            """));

        Assert.AreEqual((532, 53, 12, 213),
            (stats.View.Single(), stats.Thread.Single(), stats.NewMember.Single(), stats.Post.Single()));
        Assert.AreEqual((39, 82, 4, 3),
            (stats.SignRatio.Single(), stats.AvgTime.Single(), stats.AvgTimes.Single(), stats.Recommend.Single()));
    }

    [TestMethod]
    public void MissingGroupsLeaveSeriesEmptyAndMissingValuesKeepTheirPosition()
    {
        var stats = ForumStatisticsMapper.FromTbData(JArray.Parse("""
            [
              {"group":[{"values":[{"value":999}]},{"values":[{"value":"13"},{},{"value":7}]}]},
              null,
              {},
              {"group":[{"values":[{"value":45}]}]},
              {"group":[{},null]},
              {"group":[{},{}]},
              {"group":[{},{"values":null}]},
              {"group":[{},{"values":[{"value":32}]}]}
            ]
            """));

        int[] views = [13, 0, 7];
        CollectionAssert.AreEqual(views, stats.View.ToArray());
        Assert.IsEmpty(stats.Thread);
        Assert.IsEmpty(stats.NewMember);
        Assert.IsEmpty(stats.Post);
        Assert.IsEmpty(stats.SignRatio);
        Assert.IsEmpty(stats.AvgTime);
        Assert.IsEmpty(stats.AvgTimes);
        Assert.AreEqual(32, stats.Recommend.Single());
    }

    [TestMethod]
    public void NullStatisticEntryAndNullNumberStillRaiseDistinctConversionErrors()
    {
        var nullEntry = JArray.Parse("""[{"group":[{},{"values":[null]}]}]""");
        var nullNumber = JArray.Parse("""[{"group":[{},{"values":[{"value":null}]}]}]""");

        Assert.ThrowsExactly<InvalidOperationException>(() => ForumStatisticsMapper.FromTbData(nullEntry));
        Assert.ThrowsExactly<InvalidCastException>(() => ForumStatisticsMapper.FromTbData(nullNumber));
    }

    [TestMethod]
    public void MissingRecommendationCountersDefaultIndependently()
    {
        var totalOnly = RecomStatusMapper.FromTbData(JObject.Parse("""{"total_recommend_num":"9"}"""));
        var usedOnly = RecomStatusMapper.FromTbData(JObject.Parse("""{"used_recommend_num":4}"""));

        Assert.AreEqual((9, 0), (totalOnly.TotalRecommendNum, totalOnly.UsedRecommendNum));
        Assert.AreEqual((0, 4), (usedOnly.TotalRecommendNum, usedOnly.UsedRecommendNum));
    }
}
