#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Forums;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using DetailData = GetForumDetailResIdl.Types.DataRes;
using SquareData = GetForumSquareResIdl.Types.DataRes;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class ForumListingModelTests
{
    [TestMethod]
    public void SquarePreservesAbsentPageFlagsAndDeduplicatesByForumId()
    {
        var forums = ReadSquare(new SquareData
        {
            ForumInfo =
            {
                new SquareData.Types.RecommendForumInfo { ForumId = 19, ForumName = "茶" },
                new SquareData.Types.RecommendForumInfo { ForumId = 19, ForumName = "新茶", IsLike = 1 },
                new SquareData.Types.RecommendForumInfo { ForumId = 20, ForumName = "茶" }
            }
        });
        var empty = ReadSquare(new SquareData { Page = new Page() });

        Assert.AreEqual((0, 0, 0, 0),
            (forums.Page.CurrentPage, forums.Page.PageSize, forums.Page.TotalPage, forums.Page.TotalCount));
        Assert.IsTrue(forums.HasMore);
        Assert.IsTrue(forums.Page.HasPrevious);
        Assert.IsEmpty(empty);
        Assert.IsFalse(empty.HasMore);
        Assert.IsFalse(empty.Page.HasPrevious);
        Assert.HasCount(3, forums);
        Assert.IsFalse(forums[0].IsFollowed);
        Assert.IsTrue(forums[1].IsFollowed);
        Assert.IsFalse(forums[0].Equals(new FollowForum { Fid = 19 }));
        ulong[] ids = [19, 20];
        CollectionAssert.AreEqual(ids, forums.Distinct().Select(f => f.Fid).ToArray());
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new SquareForums([], null!)).ParamName);
    }

    [TestMethod]
    [DataRow(2147483648U, 1U)]
    [DataRow(1U, 2147483648U)]
    public void SquareRejectsCountsTooLargeForThePublicModel(uint members, uint threads)
    {
        var data = new SquareData
        {
            ForumInfo = { new SquareData.Types.RecommendForumInfo { MemberCount = members, ThreadCount = threads } }
        };

        Assert.ThrowsExactly<OverflowException>(() => ReadSquare(data));
    }

    [TestMethod]
    public void ForumSummaryRetainsCountsAndManagerPresenceWhenOptionalLabelsAreNotStrings()
    {
        var data = JObject.Parse("""
            {"id":"19","name":"茶","first_class":null,"second_class":23,"avatar":false,"slogan":{},
             "member_num":"42","post_num":91,"thread_num":17,"managers":[]}
            """).ToObject<Dictionary<string, object>>()!;

        var forum = ForumMapper.FromTbData(data);

        Assert.AreEqual(("", "", "", ""), (forum.Category, forum.Subcategory, forum.SmallAvatar, forum.Slogan));
        Assert.AreEqual("Fid: 19, Fname: 茶, Category: , Subcategory: , SmallAvatar: , Slogan: , " +
                        "MemberNum: 42, PostNum: 91, ThreadNum: 17, HasBaWu: True", forum.ToString());
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow("已有吧主", true)]
    [DataRow("招募中", false)]
    public void DetailUsesElectionTextAndDistinguishesBothAvatarSizes(string? election, bool managed)
    {
        var data = new DetailData
        {
            ForumInfo = new()
            {
                ForumId = 19, ForumName = "茶", Lv1Name = "饮食", Avatar = "small", AvatarOrigin = "original",
                Slogan = "初春", MemberCount = 51, ThreadCount = 128
            },
            ElectionTab = election is null ? null : new() { NewStrategyText = election }
        };

        var detail = ForumDetailMapper.FromTbData(DetailData.Parser.ParseFrom(data.ToByteArray()));

        Assert.AreEqual(managed, detail.HasBaWu);
        Assert.AreEqual("Fid: 19, Fname: 茶, Category: 饮食, SmallAvatar: small, OriginAvatar: original, " +
                        $"Slogan: 初春, MemberNum: 51, PostNum: 128, HasBaWu: {managed}", detail.ToString());
    }

    [TestMethod]
    public void FollowGroupsListRegularForumsFirstAndRetainSparseObjects()
    {
        var forums = FollowForumsMapper.FromTbData(JObject.Parse("""
            {"forum_list":{"gconforum":[null,{},{"name":null}],
             "non-gconforum":[{"id":"51","name":"茶","level_id":"3","cur_score":"124"}]},"has_more":"1"}
            """));

        Assert.IsTrue(forums.HasMore);
        Assert.HasCount(3, forums);
        var first = forums[0];
        Assert.AreEqual((51UL, "茶", 3, 124), (first.Fid, first.Fname, first.Level, first.Exp));
        foreach (var forum in forums.Skip(1))
            Assert.AreEqual((0UL, "", 0, 0), (forum.Fid, forum.Fname, forum.Level, forum.Exp));
    }

    [TestMethod]
    public void CurrentAndLegacyFollowsUseSeparateListsAndPaginationSources()
    {
        var current = SelfFollowForumsMapper.FromTbData(JObject.Parse("""
            {"like_forum":[{},{"forum_id":"71","forum_name":null,"is_sign":"1"}],"like_forum_has_more":"1"}
            """));
        var legacy = SelfFollowForumsV1Mapper.FromTbData(JObject.Parse("""
            {"list":[{},{"forum_id":"72","forum_name":null}],"page":{"cur_page":"4","total_page":"4"}}
            """));

        Assert.IsTrue(current.HasMore);
        Assert.HasCount(2, current);
        Assert.AreEqual((0UL, "", 0, false), (current[0].Fid, current[0].Fname, current[0].Level, current[0].IsSigned));
        Assert.AreEqual((71UL, "", true), (current[1].Fid, current[1].Fname, current[1].IsSigned));
        Assert.IsFalse(legacy.HasMore);
        Assert.IsTrue(legacy.Page.HasPrevious);
        Assert.HasCount(2, legacy);
        Assert.AreEqual((0UL, "", 0), (legacy[0].Fid, legacy[0].Fname, legacy[0].Level));
        Assert.AreEqual((72UL, ""), (legacy[1].Fid, legacy[1].Fname));
    }

    [TestMethod]
    [DataRow("{}", 0, 0, false, false)]
    [DataRow("""{"list":[],"page":{}}""", 0, 0, false, false)]
    [DataRow("""{"page":{"total_page":3}}""", 0, 3, true, false)]
    [DataRow("""{"page":{"cur_page":2}}""", 2, 0, false, true)]
    public void MissingLegacyPageFieldsDefaultIndependently(string json, int current, int total, bool more, bool previous)
    {
        var forums = SelfFollowForumsV1Mapper.FromTbData(JObject.Parse(json));

        Assert.IsEmpty(forums);
        Assert.AreEqual((current, total, more, previous),
            (forums.Page.CurrentPage, forums.Page.TotalPage, forums.HasMore, forums.Page.HasPrevious));
    }

    [TestMethod]
    public void RoomListSnapshotsAnEnumerableAndAcceptsAnAbsentSource()
    {
        var source = new List<int> { 31, 29 };
        var rooms = new RoomList(source.Select(id => new Dictionary<string, object?> { ["room_id"] = id }));
        source.Clear();

        int[] ids = [31, 29];
        CollectionAssert.AreEqual(ids, rooms.Select(room => (int)room["room_id"]!).ToArray());
        Assert.IsEmpty(new RoomList((IEnumerable<Dictionary<string, object?>>?)null));
    }

    private static SquareForums ReadSquare(SquareData data) =>
        SquareForumsMapper.FromTbData(SquareData.Parser.ParseFrom(data.ToByteArray()));
}
