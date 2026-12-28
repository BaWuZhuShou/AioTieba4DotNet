#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Threads;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using ForumPage = FrsPageResIdl.Types.DataRes;
using Search = SearchPostForumResIdl.Types.DataRes;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class ThreadModelTests
{
    [TestMethod]
    public void AbsentParentDiffersFromEmptyTabsAndDuplicateNames()
    {
        Assert.AreEqual(0, TabMapMapper.FromTbData(null).Count);
        Assert.IsEmpty(MapTabs(new Search()));
        Assert.IsEmpty(MapTabs(new Search { ExactMatch = new() }));
        Assert.IsEmpty(new TabMap());
        Assert.ThrowsExactly<ArgumentNullException>(() => new TabMap(null!));

        var input = new Search { ExactMatch = new() { TabInfo = { new FrsTabInfo { TabName = "精华", TabId = 17 } } } };
        var tabs = MapTabs(input);
        Assert.AreEqual(17, tabs["精华"]);
        Assert.IsFalse(tabs.ContainsKey("其他"));
        Assert.ThrowsExactly<KeyNotFoundException>(() => _ = tabs["其他"]);

        input.ExactMatch.TabInfo.Add(new FrsTabInfo { TabName = "精华", TabId = 19 });
        Assert.ThrowsExactly<ArgumentException>(() => MapTabs(input));
    }

    [TestMethod]
    public void TabViewsPreserveCaseAndEnumerationOrder()
    {
        var input = new Search
        {
            ExactMatch = new()
            {
                TabInfo =
                {
                    new FrsTabInfo { TabName = "Dev", TabId = 23 },
                    new FrsTabInfo { TabName = "dev", TabId = 11 }
                }
            }
        };

        var tabs = MapTabs(input);

        Assert.AreEqual(23, tabs.Map["Dev"]);
        Assert.IsTrue(tabs.TryGetValue("dev", out var id));
        Assert.AreEqual(11, id);
        Assert.IsFalse(tabs.TryGetValue("DEV", out _));
        Assert.IsTrue(tabs.ContainsKey("Dev"));
        string[] names = ["Dev", "dev"];
        int[] ids = [23, 11];
        CollectionAssert.AreEqual(names, tabs.Keys.ToArray());
        CollectionAssert.AreEqual(ids, tabs.Values.ToArray());
        KeyValuePair<string, int>[] expected = [new("Dev", 23), new("dev", 11)];
        CollectionAssert.AreEqual(expected, tabs.ToArray());
        var pairs = new List<KeyValuePair<string, int>>();
        foreach (KeyValuePair<string, int> pair in (IEnumerable)tabs)
            pairs.Add(pair);
        CollectionAssert.AreEqual(expected, pairs);
    }

    [TestMethod]
    public void ForumListingOverridesEmbeddedAuthorsAndCarriesForumAndPageIntoSummary()
    {
        var input = new ForumPage
        {
            Forum = new()
            {
                Id = 81, Name = "新吧", FirstClass = "旅行", SecondClass = "徒步",
                MemberNum = 182, PostNum = 243, ThreadNum = 54, Managers = { new ForumPage.Types.ForumInfo.Types.Manager() }
            },
            ForumRule = new() { HasForumRule = 1 },
            Page = new() { PageSize = 3, CurrentPage = 2, TotalPage = 18, TotalCount = 54, HasMore = 1, HasPrev = 1 },
            NavTabInfo = new() { Tab = { new FrsTabInfo { TabName = "路线", TabId = 32 } } },
            UserList = { new User { Id = 7, Name = "列表作者" } },
            ThreadList =
            {
                new ThreadInfo { Id = 20, AuthorId = 7, Author = new() { Name = "旧名" }, Fname = "旧吧", Fid = 15, TabId = 32 },
                new ThreadInfo { Id = 21, AuthorId = 9, Author = new() { Id = 9, Name = "内嵌作者" }, Title = "山行" }
            }
        };

        var threads = ThreadsMapper.FromTbData(ForumPage.Parser.ParseFrom(input.ToByteArray()));

        Assert.HasCount(2, threads.Objs);
        Assert.AreEqual(20L, threads.Objs[0].Tid);
        Assert.AreEqual(81L, threads.Objs[0].Fid);
        Assert.AreEqual("新吧", threads.Objs[0].Fname);
        Assert.AreEqual("列表作者", threads.Objs[0].User!.ShowName);
        Assert.AreEqual(32, threads.TabDictionary["路线"]);
        Assert.AreEqual(32, threads.Objs[0].TabId);
        Assert.AreEqual(9L, threads.Objs[1].AuthorId);
        Assert.AreEqual(0L, threads.Objs[1].User!.UserId);
        Assert.IsEmpty(threads.Objs[1].User!.ShowName);
        Assert.IsTrue(threads.HasMore);
        Assert.IsTrue(threads.Page.HasPrevious);
        Assert.IsTrue(threads.Forum.HasBaWu);
        Assert.IsTrue(threads.Forum.HasRule);
        var summary = threads.ToString();
        Assert.Contains("PageSize: 3, CurrentPage: 2, TotalPage: 18, TotalCount: 54", summary);
        Assert.Contains("Fname: 新吧, Category: 旅行, Subcategory: 徒步, MemberNum: 182, PostNum: 243, ThreadNum: 54", summary);
        Assert.Contains("TabDictionary: [路线:32], HasMore: True", summary);
        Assert.Contains("User: 列表作者", summary);
        Assert.Contains("Title: 山行", summary);
    }

    [TestMethod]
    public void ThreadKeepsItsOwnTitleVotesAndAuthorSeparateFromTheSharedPost()
    {
        var input = new ThreadInfo
        {
            Id = 41, FirstPostId = 42, AuthorId = 43, Fid = 44, Fname = "本站", Title = "求助",
            ThreadType = 71, IsShareThread = 1, IsTop = 1, IsGood = 2, IsFrsMask = 1, IsLivepost = 1,
            FirstPostContent = { new PbContent { Text = "现在" } },
            PollInfo = new() { Title = "新投票" }, Agree = new() { AgreeNum = 7, DisagreeNum = 2 },
            OriginThreadInfo = new()
            {
                Tid = "5000000001", Pid = 51, Fid = 52, Fname = "来源", Title = "原帖",
                Content = { new PbContent { Text = "当", Uid = 53 }, new PbContent { Text = "时", Uid = 54 } },
                PollInfo = new() { Title = "原投票" }
            }
        };

        var thread = MapThread(input);

        Assert.AreEqual("求助\n现在", thread.Text);
        Assert.AreEqual("本站", thread.Fname);
        Assert.AreEqual(43L, thread.AuthorId);
        Assert.IsTrue(thread.IsHelp);
        Assert.IsTrue(thread.IsShare);
        Assert.IsTrue(thread.IsTop);
        Assert.IsFalse(thread.IsGood);
        Assert.IsTrue(thread.IsHide);
        Assert.IsTrue(thread.IsLivePost);
        Assert.AreEqual("新投票", thread.VoteInfo!.Title);
        Assert.AreEqual(7L, thread.Agree);
        Assert.AreEqual(2L, thread.Disagree);
        var origin = thread.ShareOrigin;
        Assert.IsNotNull(origin);
        Assert.AreEqual(5000000001L, origin.Tid);
        Assert.AreEqual(51L, origin.Pid);
        Assert.AreEqual(52L, origin.Fid);
        Assert.AreEqual("来源", origin.Fname);
        Assert.AreEqual("原帖\n当时", origin.Text);
        Assert.AreEqual(53L, origin.AuthorId);
        Assert.AreEqual("原投票", origin.VoteInfo!.Title);
        Assert.Contains("ShareOrigin: Text: 原帖\n当时", thread.ToString());
    }

    [TestMethod]
    [DataRow(1, null)]
    [DataRow(1, 0L)]
    [DataRow(1, -1L)]
    [DataRow(0, 1L)]
    [DataRow(2, 1L)]
    public void ShareNeedsExactFlagAndPositiveOriginPostId(int flag, long? postId)
    {
        var input = new ThreadInfo
        {
            IsShareThread = flag, OriginThreadInfo = postId.HasValue ? new() { Pid = postId.Value } : null,
            FirstPostContent = { new PbContent { Text = "无标题" } }
        };

        var thread = MapThread(input);

        Assert.AreEqual("无标题", thread.Text);
        Assert.IsFalse(thread.IsHelp);
        Assert.IsFalse(thread.IsShare);
        Assert.IsNull(thread.ShareOrigin);
        Assert.IsNull(thread.VoteInfo);
        Assert.AreEqual(0L, thread.Agree);
        Assert.AreEqual(0L, thread.Disagree);
    }

    [TestMethod]
    public void UntitledEmptyOriginHasNoAuthorAndInvalidThreadIdFallsBackToZero()
    {
        var thread = MapThread(new ThreadInfo { IsShareThread = 1, OriginThreadInfo = new() { Pid = 1, Tid = "bad" } });

        Assert.IsTrue(thread.IsShare);
        var origin = thread.ShareOrigin;
        Assert.IsNotNull(origin);
        Assert.IsEmpty(origin.Text);
        Assert.AreEqual(0L, origin.Tid);
        Assert.AreEqual(0L, origin.AuthorId);
        Assert.IsNull(origin.VoteInfo);
    }

    [TestMethod]
    public void AbsentUserAndEmptyProtobufStringsHaveDistinctThreadResults()
    {
        var input = new ThreadInfo();
        Assert.ThrowsExactly<ArgumentNullException>(() => input.Fname = null!);
        var absent = MapThread(input);
        Assert.IsNull(absent.User);
        Assert.IsEmpty(absent.Fname);

        foreach (var author in new[] { new User(), new User { Name = "", NameShow = "", Intro = "", IpAddress = "" } })
        {
            var thread = MapThread(new ThreadInfo { Fname = "", Author = author });
            Assert.IsEmpty(thread.Fname);
            var user = thread.User;
            Assert.IsNotNull(user);
            Assert.IsEmpty(user.UserName);
            Assert.IsEmpty(user.NickNameNew);
            Assert.IsEmpty(user.ShowName);
            Assert.IsEmpty(user.Sign);
            Assert.IsEmpty(user.Ip);
            Assert.AreEqual(0, user.GLevel);
        }
    }

    [TestMethod]
    public void EmbeddedAuthorKeepsBothLevelsAndNormalizesOnlyThePortrait()
    {
        var thread = MapThread(new ThreadInfo
        {
            Author = new()
            {
                Id = 65, Name = "账号", NameShow = "昵称", Intro = "简介", IpAddress = "上海",
                Portrait = "face?size=1?x", LevelId = 9, UserGrowth = new() { LevelId = 12 }, IsBawu = 1
            }
        });

        var author = thread.User;
        Assert.IsNotNull(author);
        Assert.AreEqual(65L, author.UserId);
        Assert.AreEqual("账号", author.LogName);
        Assert.AreEqual("昵称", author.ShowName);
        Assert.AreEqual("简介", author.Sign);
        Assert.AreEqual("上海", author.Ip);
        Assert.AreEqual("face", author.Portrait);
        Assert.AreEqual(9, author.Level);
        Assert.AreEqual(12, author.GLevel);
        Assert.IsTrue(author.IsBawu);
    }

    [TestMethod]
    public void JsonPageDefaultsIndividualMissingNumbersAndRequiresExactNavigationFlags()
    {
        var absent = AtMessagesMapper.FromTbData(new JObject()).Page;
        Assert.AreEqual(0, absent.CurrentPage);
        Assert.IsFalse(absent.HasMore);

        var partial = AtMessagesMapper.FromTbData(JObject.Parse("""
            {"page":{"page_size":8,"total_count":14,"has_more":2,"has_prev":1}}
            """)).Page;
        Assert.AreEqual(8, partial.PageSize);
        Assert.AreEqual(0, partial.CurrentPage);
        Assert.AreEqual(0, partial.TotalPage);
        Assert.AreEqual(14, partial.TotalCount);
        Assert.IsFalse(partial.HasMore);
        Assert.IsTrue(partial.HasPrevious);
    }

    private static TabMap MapTabs(Search search) => TabMapMapper.FromTbData(Search.Parser.ParseFrom(search.ToByteArray()));

    private static AioTieba4DotNet.Models.Threads.Thread MapThread(ThreadInfo input) =>
        ThreadMapper.FromTbData(ThreadInfo.Parser.ParseFrom(input.ToByteArray()));
}
