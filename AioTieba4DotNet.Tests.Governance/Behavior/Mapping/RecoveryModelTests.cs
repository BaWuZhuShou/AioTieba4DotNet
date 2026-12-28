#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Threads;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class RecoveryModelTests
{
    [TestMethod]
    public void MissingDetailOrThreadLeavesContentEmptyAndStillReadsIndependentUser()
    {
        Assert.IsEmpty(RecoverInfoMapper.FromTbData(null).Text);
        var info = RecoverInfoMapper.FromTbData(JObject.Parse("""
            {"thread_info":null,"user_info":{"user_name":"账号","show_nickname":"昵称","user_nickname":"忽略"}}
            """));

        Assert.AreEqual(0L, info.Tid);
        Assert.AreEqual(0L, info.Pid);
        Assert.IsEmpty(info.Text);
        Assert.IsEmpty(info.Content.Frags);
        Assert.AreEqual("昵称", info.User.ShowName);
        Assert.AreEqual("账号", info.User.LogName);
        Assert.AreEqual("账号", info.User.ToString());

        var partial = RecoverInfoMapper.FromTbData(JObject.Parse("""{"thread_info":{}}"""));
        Assert.AreEqual(0L, partial.Tid);
        Assert.AreEqual(0L, partial.Pid);
        Assert.IsEmpty(partial.Text);
        Assert.IsEmpty(partial.User.LogName);
    }

    [TestMethod]
    public void DetailJoinsOnlyTextThenAppendsPicturesWithOriginalHashAndDimensions()
    {
        var info = RecoverInfoMapper.FromTbData(JObject.Parse("""
            {"thread_info":{"thread_id":5000000001,"post_id":5000000002,"title":"标题",
              "content_detail":[null,{},{"type":2,"value":"跳过"},{"type":1,"value":"甲"},
                                {"type":1},{"type":1,"value":null},{"type":1,"value":"乙"}],
              "all_pics":[null,{"url":"https://img.test/ABCDef0123456789ABCDef0123456789.png","width":19,"height":23},
                          {"url":"https://img.test/short.jpg"},{},{"url":null}]}}
            """));

        Assert.AreEqual(5000000001L, info.Tid);
        Assert.AreEqual(5000000002L, info.Pid);
        Assert.AreEqual("标题\n甲乙", info.Text);
        var content = info.Content;
        string[] texts = ["甲", "", "", "乙"];
        CollectionAssert.AreEqual(texts, content.Texts.Select(text => text.Text).ToArray());
        Assert.HasCount(4, content.Images);
        var first = content.Images[0];
        Assert.AreEqual("ABCDef0123456789ABCDef0123456789", first.Hash);
        Assert.AreEqual(19, first.ShowWidth);
        Assert.AreEqual(23, first.ShowHeight);
        Assert.IsEmpty(content.Images[1].Hash);
        Assert.AreEqual(0, content.Images[1].ShowWidth);
        Assert.AreEqual(0, content.Images[1].ShowHeight);
        Assert.IsEmpty(content.Images[2].Src);
        Assert.IsEmpty(content.Images[3].Src);
        Assert.HasCount(8, content.Frags);
        Assert.AreSame(content.Texts[3], content.Frags[3]);
        Assert.AreSame(first, content.Frags[4]);
        int[] indices = [0, 1, 2, 3, 4, 5, 6, 7];
        CollectionAssert.AreEqual(indices, content.Frags.Select(fragment => fragment.Index).ToArray());
    }

    [TestMethod]
    public void EmptyPostFallsBackToThreadButPartialPostNeverBorrowsItsAuthorOrAbstract()
    {
        var recovers = RecoversMapper.FromTbData(JObject.Parse("""
            {"data":{"page":{"pn":2,"rn":4,"has_more":1},"thread_list":[null,
              {"thread_info":{"tid":101,"abstract":"主题","user_name":"楼主"},"post_info":{}},
              {"thread_info":{"tid":102,"abstract":"上文","user_name":"忽略"},
               "post_info":{"pid":203,"abstract":"楼层","user_nickname":"层主","show_nickname":"忽略"},
               "op_info":{"name":"吧主","time":301}},
              {"thread_info":{"tid":103,"abstract":"上文","user_name":"忽略"},"post_info":{"pid":204}},
              {"thread_info":{"tid":104,"abstract":"仅主题"}}]}}
            """));

        Assert.HasCount(4, recovers);
        Assert.AreEqual(2, recovers.Page.CurrentPage);
        Assert.AreEqual(4, recovers.Page.PageSize);
        Assert.IsTrue(recovers.Page.HasPrevious);
        Assert.IsTrue(recovers.HasMore);
        Assert.AreEqual(101L, recovers[0].Tid);
        Assert.AreEqual(0L, recovers[0].Pid);
        Assert.AreEqual("主题", recovers[0].Text);
        Assert.AreEqual("楼主", recovers[0].User.ShowName);
        Assert.AreEqual(102L, recovers[1].Tid);
        Assert.AreEqual(203L, recovers[1].Pid);
        Assert.AreEqual("楼层", recovers[1].Text);
        Assert.AreEqual("层主", recovers[1].User.NickName);
        Assert.AreEqual("吧主", recovers[1].OperatorShowName);
        Assert.AreEqual(301, recovers[1].OperatorTime);
        Assert.AreEqual(204L, recovers[2].Pid);
        Assert.IsEmpty(recovers[2].Text);
        Assert.IsEmpty(recovers[2].User.ShowName);
        Assert.AreEqual("仅主题", recovers[3].Text);
        Assert.AreEqual(0L, recovers[3].Pid);
    }

    [TestMethod]
    public void MissingRecoveryAndExplicitNullStringsProduceEmptyRecord()
    {
        foreach (var item in new[]
                 {
                     RecoverMapper.FromTbData(null),
                     RecoverMapper.FromTbData(new JObject()),
                     RecoverMapper.FromTbData(JObject.Parse("""
                         {"thread_info":{"abstract":null,"user_nickname":null,"portrait":null,"user_name":null},
                          "op_info":{"name":null}}
                         """))
                 })
        {
            Assert.IsEmpty(item.Text);
            Assert.IsEmpty(item.User.ShowName);
            Assert.IsEmpty(item.User.Portrait);
            Assert.IsEmpty(item.OperatorShowName);
            Assert.AreEqual(0, item.OperatorTime);
            Assert.AreEqual(0L, item.Tid);
            Assert.AreEqual(0L, item.Pid);
            Assert.IsFalse(item.IsFloor);
            Assert.IsFalse(item.IsHide);
        }
    }

    [TestMethod]
    [DataRow("""{"is_foor":true,"is_frs_mask":false}""", true, false)]
    [DataRow("""{"is_foor":0,"is_frs_mask":-2}""", false, true)]
    [DataRow("""{"is_foor":"1","is_frs_mask":"0"}""", true, false)]
    [DataRow("""{"is_foor":"False","is_frs_mask":"TrUe"}""", false, true)]
    [DataRow("""{"is_foor":"2","is_frs_mask":"yes"}""", false, false)]
    [DataRow("""{"is_floor":true,"is_foor":null,"is_frs_mask":1.0}""", false, false)]
    public void FloorAndHideFlagsRespectTokenTypesAndOriginalFieldSpelling(string json, bool floor, bool hidden)
    {
        var item = RecoverMapper.FromTbData(JObject.Parse(json));
        Assert.AreEqual(floor, item.IsFloor);
        Assert.AreEqual(hidden, item.IsHide);
    }

    [TestMethod]
    public void MissingListAndPageFieldsAreEmptyWithoutInventingNavigation()
    {
        foreach (var list in new[]
                 {
                     RecoversMapper.FromTbData(null),
                     RecoversMapper.FromTbData(new JObject()),
                     RecoversMapper.FromTbData(JObject.Parse("""{"data":{"thread_list":{},"page":{}}}"""))
                 })
        {
            Assert.IsEmpty(list);
            Assert.AreEqual(0, list.Page.CurrentPage);
            Assert.AreEqual(0, list.Page.PageSize);
            Assert.IsFalse(list.HasMore);
            Assert.IsFalse(list.Page.HasPrevious);
        }

        var first = RecoversMapper.FromTbData(JObject.Parse("""{"data":{"page":{"pn":1,"has_more":2}}}"""));
        Assert.IsFalse(first.HasMore);
        Assert.IsFalse(first.Page.HasPrevious);
        Assert.ThrowsExactly<ArgumentNullException>(() => new Recovers([], null!));
    }

    [TestMethod]
    public void InvalidNumericFieldsKeepTheirConversionErrors()
    {
        Assert.ThrowsExactly<FormatException>(() =>
            RecoverInfoMapper.FromTbData(JObject.Parse("""{"thread_info":{"post_id":"bad"}}""")));
        Assert.ThrowsExactly<OverflowException>(() =>
            RecoverMapper.FromTbData(JObject.Parse("""{"is_foor":2147483648}""")));
    }

    [TestMethod]
    public void RecoveryIdentityUsesCaseSensitivePortraitBeforeQueryEvenWhenNamesChange()
    {
        var user = RecoverInfoMapper.FromTbData(JObject.Parse("""
            {"user_info":{"show_nickname":"昵称","portrait":"Face?size=1?other"}}
            """)).User;
        var renamed = RecoverMapper.FromTbData(JObject.Parse("""
            {"thread_info":{"user_name":"新账号","portrait":"Face"}}
            """)).User;

        Assert.AreEqual("昵称/Face", user.LogName);
        Assert.AreEqual("Face", user.ToString());
        Assert.AreEqual("新账号", renamed.LogName);
        var seen = new HashSet<RecoverUser> { user };
        Assert.IsTrue(seen.Contains(renamed));
        Assert.IsFalse(user.Equals(new RecoverUser { Portrait = "face" }));
        Assert.IsFalse(user.Equals(null));
    }
}
