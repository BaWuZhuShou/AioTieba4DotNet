#nullable enable
using System;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Models.Shared;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Profile = ProfileResIdl.Types.DataRes;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class UserProfileModelTests
{
    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{"uname":null,"show_nickname":null,"portrait":null}""")]
    public void MissingWebIdentityFallsBackToTheNumericId(string json)
    {
        var user = UserInfoGuInfoWebMapper.FromTbData(JObject.Parse(json));

        Assert.AreEqual(0L, user.UserId);
        Assert.IsEmpty(user.Portrait);
        Assert.IsEmpty(user.UserName);
        Assert.IsEmpty(user.NickNameNew);
        Assert.AreEqual("0", user.LogName);
    }

    [TestMethod]
    public void WebHidesOnlyAnExactDecimalIdUsedAsTheAccountName()
    {
        var data = JObject.Parse("""
            {"uid":42,"uname":"42","show_nickname":"小舟","portrait":"boat?size=1"}
            """);
        var exact = UserInfoGuInfoWebMapper.FromTbData(data);
        data["uname"] = "042";
        var padded = UserInfoGuInfoWebMapper.FromTbData(data);

        Assert.AreEqual(42L, exact.UserId);
        Assert.IsEmpty(exact.UserName);
        Assert.AreEqual("小舟", exact.NickNameNew);
        Assert.AreEqual("小舟/boat", exact.LogName);
        Assert.AreEqual("042", padded.UserName);
        Assert.AreEqual("042", padded.LogName);
        Assert.AreEqual("小舟", padded.ShowName);
    }

    [TestMethod]
    public void WebRejectsAnExplicitNullId()
    {
        var data = JObject.Parse("""{"uid":null}""");

        Assert.ThrowsExactly<InvalidCastException>(() => UserInfoGuInfoWebMapper.FromTbData(data));
    }

    [TestMethod]
    public void CreatorAndSelfUseDifferentNicknameSlotsAndIdentifiers()
    {
        var creator = UserInfoJsonMapper.FromTbData(JObject.Parse("""
            {"id":15,"name":"作者","name_show":"笔名","portrait":"pen?large"}
            """));
        var self = UserInfoSelfInitMapper.FromTbData(JObject.Parse("""
            {"tieba_uid":"5000000003","user_name":"本人","name_show":"曾用名"}
            """));

        Assert.AreEqual(15L, creator.UserId);
        Assert.AreEqual("作者", creator.LogName);
        Assert.AreEqual("笔名", creator.NickNameNew);
        Assert.IsEmpty(creator.NickNameOld);
        Assert.AreEqual("pen", creator.Portrait);
        Assert.AreEqual(5000000003L, self.TiebaUid);
        Assert.AreEqual("本人", self.LogName);
        Assert.IsEmpty(self.NickNameNew);
        Assert.AreEqual("曾用名", self.NickNameOld);
        Assert.AreEqual("曾用名", self.ShowName);
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{"name":null,"name_show":null,"user_name":null,"portrait":null}""")]
    public void CreatorAndSelfDefaultMissingOrNullNamesToEmptyStrings(string json)
    {
        var data = JObject.Parse(json);
        var creator = UserInfoJsonMapper.FromTbData(data);
        var self = UserInfoSelfInitMapper.FromTbData(data);

        Assert.AreEqual(0L, creator.UserId);
        Assert.IsEmpty(creator.UserName);
        Assert.IsEmpty(creator.NickNameNew);
        Assert.IsEmpty(creator.Portrait);
        Assert.AreEqual(0L, self.TiebaUid);
        Assert.IsEmpty(self.UserName);
        Assert.IsEmpty(self.NickNameOld);
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{"vipInfo":[],"tb_age":"-"}""")]
    [DataRow("""
        {"vipInfo":{},"name":null,"name_show":null,"show_nickname":null,"portrait":null,
         "gender":null,"post_num":null,"followed_count":null}
        """)]
    public void PanelDefaultsMissingDetailsAndAcceptsAnAgePlaceholder(string json)
    {
        var user = UserInfoPanelMapper.FromTbData(JObject.Parse(json));

        Assert.IsFalse(user.IsVip);
        Assert.AreEqual(0f, user.Age);
        Assert.AreEqual(Gender.Female, user.Gender);
        Assert.IsEmpty(user.UserName);
        Assert.IsEmpty(user.NickNameNew);
        Assert.IsEmpty(user.NickNameOld);
        Assert.IsEmpty(user.Portrait);
        Assert.AreEqual(0, user.PostNum);
        Assert.AreEqual(0, user.FanNum);
    }

    [TestMethod]
    public void PanelUsesNewNicknameAndExpandsPostCountIndependentlyOfFans()
    {
        var user = UserInfoPanelMapper.FromTbData(JObject.Parse("""
            {
              "vipInfo":{"v_status":3},"tb_age":"2.5","gender":"male","portrait":"cat?size=3",
              "name":"账号","show_nickname":"新昵称","name_show":"旧昵称","post_num":"2万","followed_count":"35"
            }
            """));

        Assert.IsTrue(user.IsVip);
        Assert.AreEqual(2.5f, user.Age);
        Assert.AreEqual(Gender.Male, user.Gender);
        Assert.AreEqual("cat", user.Portrait);
        Assert.AreEqual("账号", user.LogName);
        Assert.AreEqual("新昵称", user.ShowName);
        Assert.AreEqual("旧昵称", user.NickNameOld);
        Assert.AreEqual(20000, user.PostNum);
        Assert.AreEqual(35, user.FanNum);
    }

    [TestMethod]
    public void PanelDoesNotTreatOtherVipStatusCodesAsSuperMembership()
    {
        var user = UserInfoPanelMapper.FromTbData(JObject.Parse("""
            {"vipInfo":{"v_status":2},"show_nickname":null,"name_show":"旧名"}
            """));

        Assert.IsFalse(user.IsVip);
        Assert.AreEqual("旧名", user.ShowName);
    }

    [TestMethod]
    public void PanelRejectsMalformedAgeApartFromTheDashPlaceholder()
    {
        var data = JObject.Parse("""{"tb_age":"unknown"}""");

        Assert.ThrowsExactly<FormatException>(() => UserInfoPanelMapper.FromTbData(data));
    }

    [TestMethod]
    public void AppUserPreservesIdentityAndGrowthAfterRoundTrip()
    {
        AssertDefaultUser(UserInfoGuInfoAppMapper.FromTbData(User.Parser.ParseFrom(new User().ToByteArray())));
        AssertFullUser(UserInfoGuInfoAppMapper.FromTbData(User.Parser.ParseFrom(FullUser().ToByteArray())));
    }

    [TestMethod]
    public void TiebaUidLookupPreservesIdentityAndGrowthAfterRoundTrip()
    {
        AssertDefaultUser(UserInfoTUidMapper.FromTbData(User.Parser.ParseFrom(new User().ToByteArray())));
        AssertFullUser(UserInfoTUidMapper.FromTbData(User.Parser.ParseFrom(FullUser().ToByteArray())));
    }

    [TestMethod]
    public void ProfilePreservesIdentityAndDistinguishesAbsentFromEnabledImagesWithoutState()
    {
        var blank = new Profile { User = new User() };
        var input = new Profile { User = FullUser(), UserAgreeInfo = new() { TotalAgreeNum = 56 } };
        input.User.VirtualImageInfo = new() { IssetVirtualImage = 1 };

        var empty = UserInfoPfMapper.FromTbData(Profile.Parser.ParseFrom(blank.ToByteArray()));
        var full = UserInfoPfMapper.FromTbData(Profile.Parser.ParseFrom(input.ToByteArray()));

        AssertDefaultUser(empty);
        Assert.AreEqual(0, empty.AgreeNum);
        Assert.IsFalse(empty.VImage.Enabled);
        Assert.IsEmpty(empty.VImage.State);
        AssertFullUser(full);
        Assert.AreEqual(56, full.AgreeNum);
        Assert.IsTrue(full.VImage.Enabled);
        Assert.IsEmpty(full.VImage.State);
    }

    [TestMethod]
    public void DisabledProfileAndThreadImagesStillExposeTheirOwnStatus()
    {
        var input = new Profile
        {
            User = new User { VirtualImageInfo = new() { IssetVirtualImage = 2, PersonalState = new() { Text = "资料状态" } } }
        };
        var thread = new ThreadInfo { CustomFigure = new(), CustomState = new() { Content = "帖子状态" } };

        var profile = UserInfoPfMapper.FromTbData(Profile.Parser.ParseFrom(input.ToByteArray()));
        var image = VirtualImagePfMapper.FromTbData(ThreadInfo.Parser.ParseFrom(thread.ToByteArray()));

        Assert.IsFalse(profile.VImage.Enabled);
        Assert.AreEqual("资料状态", profile.VImage.State);
        Assert.IsFalse(image.Enabled);
        Assert.AreEqual("帖子状态", image.State);
    }

    private static User FullUser() => new()
    {
        Id = 91, Name = "账号", NameShow = "昵称", Intro = "签名", IpAddress = "杭州", Portrait = "face?x=1",
        TiebaUid = "5000000009", TbAge = "3.25", UserGrowth = new() { LevelId = 8 },
        PostNum = 12, FansNum = 23, ConcernNum = 34, MyLikeNum = 45
    };

    private static void AssertDefaultUser(UserInfo user)
    {
        Assert.IsEmpty(user.UserName);
        Assert.IsEmpty(user.NickNameNew);
        Assert.IsEmpty(user.Sign);
        Assert.IsEmpty(user.Ip);
        Assert.IsEmpty(user.Portrait);
        Assert.AreEqual("0", user.LogName);
        Assert.AreEqual(0, user.GLevel);
    }

    private static void AssertFullUser(UserInfo user)
    {
        Assert.AreEqual(91L, user.UserId);
        Assert.AreEqual("账号", user.UserName);
        Assert.AreEqual("昵称", user.NickNameNew);
        Assert.AreEqual("昵称", user.ShowName);
        Assert.AreEqual("签名", user.Sign);
        Assert.AreEqual("杭州", user.Ip);
        Assert.AreEqual("face", user.Portrait);
        Assert.AreEqual(5000000009L, user.TiebaUid);
        Assert.AreEqual(3.25f, user.Age);
        Assert.AreEqual(8, user.GLevel);
        Assert.AreEqual(12, user.PostNum);
        Assert.AreEqual(23, user.FanNum);
        Assert.AreEqual(34, user.FollowNum);
        Assert.AreEqual(45, user.ForumNum);
    }
}
