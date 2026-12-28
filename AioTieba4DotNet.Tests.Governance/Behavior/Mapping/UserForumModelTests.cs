#nullable enable
using System;
using AioTieba4DotNet.Internal.Mapping;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class UserForumModelTests
{
    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{"user_info":{},"forum_info":{},"user_forum_info":{}}""")]
    [DataRow("""{"user_info":null,"forum_info":null,"user_forum_info":null}""")]
    public void MissingOrEmptyParentsLeaveTheUserAndForumUnranked(string json)
    {
        var empty = UserForumInfoMapper.FromTbData(JObject.Parse(json));

        Assert.AreEqual(0L, empty.User.UserId);
        Assert.IsEmpty(empty.User.Portrait);
        Assert.IsEmpty(empty.User.NickNameNew);
        Assert.IsFalse(empty.User.IsLike);
        Assert.IsEmpty(empty.Fname);
        Assert.IsEmpty(empty.SmallAvatar);
        Assert.IsFalse(empty.IsFollow);
        Assert.AreEqual(0, empty.FollowDays);
        Assert.AreEqual(0, empty.SignDays);
        Assert.AreEqual(0, empty.ThreadNum);
        Assert.AreEqual(0, empty.DayPostNum);
        Assert.AreEqual(0, empty.MemberRank);
        Assert.AreEqual(0, empty.DaySignRank);
        Assert.AreEqual(0, empty.Level);
        Assert.IsEmpty(empty.LevelName);
        Assert.AreEqual(0, empty.Exp);
        Assert.AreEqual(0, empty.LevelupExp);
        Assert.IsEmpty(empty.RoleName);
        Assert.IsEmpty(empty.Identify);
        Assert.AreEqual(0, empty.HighLightSignDays);
    }

    [TestMethod]
    public void MissingForumParentAndExplicitFieldsMapIndependently()
    {
        var empty = UserForumInfoMapper.FromTbData(JObject.Parse("""
            {"user_info":{"id":55,"is_like":1},"forum_info":{"forum_name":"摄影"}}
            """));
        var full = UserForumInfoMapper.FromTbData(JObject.Parse("""
            {
              "user_info":{"id":81,"portrait":"reader?size=1","name":"访客","is_like":0},
              "forum_info":{"forum_name":"旅行","forum_avatar":"lake?small"},
              "user_forum_info":{
                "is_follow":1,"follow_days":17,"sign_days":3,"thread_num":24,"day_post_num":5,
                "member_no":68,"day_sign_no":7,"level_id":9,"level_name":"向导",
                "cur_score":423,"levelup_score":600,"role_name":"吧务","identify":"认证",
                "high_light_sign_days":12
              }
            }
            """));

        Assert.IsFalse(empty.IsFollow);
        Assert.IsTrue(empty.User.IsLike);
        Assert.AreEqual(55L, empty.User.UserId);
        Assert.AreEqual("摄影", empty.Fname);
        Assert.IsTrue(full.IsFollow);
        Assert.AreEqual(17, full.FollowDays);
        Assert.AreEqual(3, full.SignDays);
        Assert.AreEqual(24, full.ThreadNum);
        Assert.AreEqual(5, full.DayPostNum);
        Assert.AreEqual(68, full.MemberRank);
        Assert.AreEqual(7, full.DaySignRank);
        Assert.AreEqual(9, full.Level);
        Assert.AreEqual("向导", full.LevelName);
        Assert.AreEqual(423, full.Exp);
        Assert.AreEqual(600, full.LevelupExp);
        Assert.AreEqual("吧务", full.RoleName);
        Assert.AreEqual("认证", full.Identify);
        Assert.AreEqual(12, full.HighLightSignDays);
        Assert.AreEqual("旅行", full.Fname);
        Assert.AreEqual("lake?small", full.SmallAvatar);
        Assert.AreEqual(81L, full.User.UserId);
        Assert.IsFalse(full.User.IsLike);
        Assert.IsEmpty(full.User.UserName);
        Assert.AreEqual("访客", full.User.NickNameNew);
        Assert.AreEqual("访客/reader", full.User.LogName);
    }

    [TestMethod]
    public void NullLabelsAndPortraitsDoNotDiscardIdsOrLevels()
    {
        var result = UserForumInfoMapper.FromTbData(JObject.Parse("""
            {
              "user_info":{"id":71,"name":null,"portrait":null},
              "forum_info":{"forum_name":null,"forum_avatar":null},
              "user_forum_info":{"level_id":8,"level_name":null,"identify":null,"role_name":null}
            }
            """));

        Assert.AreEqual("71", result.User.LogName);
        Assert.IsEmpty(result.User.NickNameNew);
        Assert.IsEmpty(result.User.Portrait);
        Assert.IsEmpty(result.Fname);
        Assert.IsEmpty(result.SmallAvatar);
        Assert.AreEqual(8, result.Level);
        Assert.IsEmpty(result.LevelName);
        Assert.IsEmpty(result.Identify);
        Assert.IsEmpty(result.RoleName);
    }

    [TestMethod]
    [DataRow("""{"user_forum_info":{"level_id":null}}""")]
    [DataRow("""{"user_info":{"id":null}}""")]
    public void ExplicitNullForANumericFieldIsInvalid(string json)
    {
        var data = JObject.Parse(json);

        Assert.ThrowsExactly<InvalidCastException>(() => UserForumInfoMapper.FromTbData(data));
    }
}
