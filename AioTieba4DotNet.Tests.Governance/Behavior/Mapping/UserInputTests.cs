#nullable enable
using System;
using System.Threading.Tasks;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using MsgInfo = GetGroupMsgResIdl.Types.DataRes.Types.GroupMsg.Types.MsgInfo;
using Reply = ReplyMeResIdl.Types.DataRes.Types.ReplyList;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class UserInputTests
{
    [TestMethod]
    public void GeneratedUserStringsRejectNullBeforeMapping()
    {
        var user = new User();
        var sender = new MsgInfo.Types.UserInfo();
        Assert.ThrowsExactly<ArgumentNullException>(() => user.Name = null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => user.NameShow = null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => user.Intro = null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => user.IpAddress = null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => sender.Portrait = null!);
    }

    [TestMethod]
    public void ReplyDistinguishesAbsentUsersFromDefaultAndExplicitEmptyFields()
    {
        var input = new Reply
        {
            Replyer = new User(),
            QuoteUser = new User
            {
                Name = "", NameShow = "", Intro = "", IpAddress = "", PrivSets = new(),
                VipInfo = new(), NewGodData = new(), TbAge = "?", TiebaUid = "invalid"
            }
        };

        var reply = ReplyMessageMapper.FromTbData(Reply.Parser.ParseFrom(input.ToByteArray()));

        Assert.IsNull(reply.ThreadAuthorUser);
        foreach (var user in new[] { reply.Replyer, reply.QuoteUser })
        {
            Assert.IsNotNull(user);
            Assert.AreEqual("", user.UserName);
            Assert.AreEqual("", user.NickNameNew);
            Assert.AreEqual("", user.ShowName);
            Assert.AreEqual("0", user.LogName);
            Assert.AreEqual("", user.Sign);
            Assert.AreEqual("", user.Ip);
            Assert.AreEqual(0, user.GLevel);
            Assert.AreEqual(0L, user.TiebaUid);
            Assert.AreEqual(0f, user.Age);
            Assert.IsEmpty(user.Icons);
            Assert.IsFalse(user.IsVip);
            Assert.IsFalse(user.IsGod);
            Assert.AreEqual(PrivLike.Public, user.PrivLike);
            Assert.AreEqual(PrivReply.All, user.PrivReply);
        }
    }

    [TestMethod]
    public void ReplyExposesAuthorDetailsAndIndependentPrivacySettings()
    {
        var input = new Reply
        {
            Replyer = new User
            {
                Id = 59, Name = "账号", NameShow = "昵称", Portrait = "face?size=1?x", Intro = "签名",
                IpAddress = "上海", Gender = 2, TiebaUid = "5000000001", TbAge = "1.25",
                PostNum = 12, FansNum = 23, ConcernNum = 34, MyLikeNum = 45,
                UserGrowth = new() { LevelId = 7 }, PrivSets = new() { Like = 3, Reply = 5 },
                NewGodData = new() { Status = 2 }, VipInfo = new() { VStatus = 2 },
                Iconinfo = { new User.Types.Icon { Name = "星" }, new User.Types.Icon(), new User.Types.Icon { Name = "月" } }
            },
            QuoteUser = new User
            {
                NewTshowIcon = { new User.Types.TshowInfo() }, PrivSets = new() { Like = 0, Reply = 99 }
            }
        };

        var reply = ReplyMessageMapper.FromTbData(Reply.Parser.ParseFrom(input.ToByteArray()));

        var user = reply.Replyer;
        Assert.IsNotNull(user);
        Assert.AreEqual(59L, user.UserId);
        Assert.AreEqual("账号", user.LogName);
        Assert.AreEqual("昵称", user.NickNameNew);
        Assert.IsEmpty(user.NickNameOld);
        Assert.AreEqual("昵称", user.ShowName);
        Assert.AreEqual("face", user.Portrait);
        Assert.AreEqual("签名", user.Sign);
        Assert.AreEqual("上海", user.Ip);
        Assert.AreEqual(Gender.Female, user.Gender);
        Assert.AreEqual(5000000001L, user.TiebaUid);
        Assert.AreEqual(1.25f, user.Age);
        Assert.AreEqual(7, user.GLevel);
        Assert.AreEqual(12, user.PostNum);
        Assert.AreEqual(23, user.FanNum);
        Assert.AreEqual(34, user.FollowNum);
        Assert.AreEqual(45, user.ForumNum);
        Assert.IsTrue(user.IsGod);
        Assert.IsTrue(user.IsVip);
        string[] expectedIcons = ["星", "月"];
        CollectionAssert.AreEqual(expectedIcons, user.Icons);
        Assert.AreEqual(PrivLike.Hide, user.PrivLike);
        Assert.AreEqual(PrivReply.Fans, user.PrivReply);
        Assert.IsNotNull(reply.QuoteUser);
        Assert.IsTrue(reply.QuoteUser.IsVip);
        Assert.AreEqual(PrivLike.Public, reply.QuoteUser.PrivLike);
        Assert.AreEqual((PrivReply)99, reply.QuoteUser.PrivReply);
    }

    [TestMethod]
    public void MissingMessageSenderUsesAnEmptyUser()
    {
        var message = WsMessageMapper.FromTbData(4, 1, new MsgInfo());
        Assert.AreEqual(0L, message.User.UserId);
        Assert.AreEqual("", message.User.Portrait);
        Assert.AreEqual("", message.User.ShowName);
        Assert.AreEqual("0", message.User.ToString());
    }

    [TestMethod]
    [DataRow(null, "", "", "17")]
    [DataRow("", "", "", "17")]
    [DataRow("face?x=1", "", "face", "face")]
    [DataRow("pic", "作者", "pic", "作者")]
    public void SenderPortraitSurvivesRoundTripWithoutQuery(string? portrait, string name, string expected,
        string text)
    {
        var input = new MsgInfo { UserInfo = new() { UserId = 17, UserName = name } };
        if (portrait != null)
            input.UserInfo.Portrait = portrait;

        var message = WsMessageMapper.FromTbData(4, 1, MsgInfo.Parser.ParseFrom(input.ToByteArray()));

        Assert.AreEqual(17L, message.User.UserId);
        Assert.AreEqual(name, message.User.ShowName);
        Assert.AreEqual(expected, message.User.Portrait);
        Assert.AreEqual(text, message.User.ToString());
    }

    [TestMethod]
    public void HistoryHasNoUserWithoutAPostAndPrefersThePostDisplayName()
    {
        Assert.IsNull(UserInfoMapper.FromTbData((PostInfoList?)null));
        var post = new PostInfoList { UserId = 19, UserName = "作者", NameShow = "显示名", UserPortrait = "pic?small" };

        var user = UserInfoMapper.FromTbData(PostInfoList.Parser.ParseFrom(post.ToByteArray()));

        Assert.IsNotNull(user);
        Assert.AreEqual(19L, user.UserId);
        Assert.AreEqual("作者", user.LogName);
        Assert.AreEqual("显示名", user.ShowName);
        Assert.AreEqual("pic", user.Portrait);
    }

    [TestMethod]
    [DataRow("{}", 0L, "", "", "")]
    [DataRow("""{"name":null,"portrait":null,"name_show":null}""", 0L, "", "", "")]
    [DataRow("""{"id":"34","name":"账号","portrait":"p?x","name_show":"昵称"}""", 34L, "账号", "p", "昵称")]
    public void MentionMapsAnExistingReplyerEvenWhenItsFieldsAreMissing(string json, long id,
        string name, string portrait, string display)
    {
        var message = AtMessageMapper.FromTbData(new JObject { ["replyer"] = JObject.Parse(json) });

        Assert.IsNotNull(message.Replyer);
        Assert.AreEqual(id, message.Replyer.UserId);
        Assert.AreEqual(name, message.Replyer.UserName);
        Assert.AreEqual(portrait, message.Replyer.Portrait);
        Assert.AreEqual(display, message.Replyer.ShowName);
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{"name":null,"portrait":null}""")]
    public async Task LoginWithAnEmptyProfileStillReturnsTheToken(string profile)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(authenticated: true);
        transport.ExpectJson(ForumLookupTestTransport.LoginPath,
            $$$"""{"error_code":0,"user":{{{profile}}},"anti":{"tbs":"fresh"}}""");

        var login = await client.Users.LoginAsync();

        Assert.AreEqual(0L, login.User.UserId);
        Assert.AreEqual("", login.User.UserName);
        Assert.AreEqual("", login.User.Portrait);
        Assert.AreEqual("0", login.User.LogName);
        Assert.AreEqual("fresh", login.Tbs);
        Assert.AreEqual("fresh", await client.Users.GetTbsAsync());
        transport.AssertComplete(ForumLookupTestTransport.LoginPath);
    }
}
