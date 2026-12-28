#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Forums;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using ReplyData = FrsPageResIdl4lp.Types.DataRes;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class ForumSearchModelTests
{
    [TestMethod]
    public void MissingPageDiffersFromZeroPage()
    {
        var missing = ReadReplies(new ReplyData());
        var explicitZero = ReadReplies(new ReplyData { Page = new Page { HasMore = 0, HasPrev = 0 } });

        Assert.IsTrue(missing.Page.HasMore);
        Assert.IsTrue(missing.Page.HasPrevious);
        Assert.IsFalse(explicitZero.Page.HasMore);
        Assert.IsFalse(explicitZero.Page.HasPrevious);
        Assert.AreEqual((0, 0), (missing.Page.CurrentPage, explicitZero.Page.CurrentPage));
    }

    [TestMethod]
    public void LaterReplyPageKeepsAuthorAndLastReplyerIdentitiesSeparate()
    {
        var replies = ReadReplies(new ReplyData
        {
            Forum = new() { Id = 16, Name = "茶" },
            Page = new Page { CurrentPage = 3, PageSize = 10, TotalPage = 3, TotalCount = 24, HasPrev = 1 },
            ThreadList =
            {
                new ThreadInfo
                {
                    Id = 51, FirstPostId = 75, Title = "春茶", CreateTime = 42, LastTimeInt = 65, IsGood = 1,
                    Author = new User { Id = 81, Name = "lin", NameShow = "林", Portrait = "tb.a?t=3" },
                    LastReplyer = new User { Id = 92, Name = "he", NameShow = "何" }
                },
                new ThreadInfo
                {
                    Id = 52, FirstPostId = 76, IsTop = 1,
                    Author = new User { Id = 82, NameShow = "王", Portrait = "tb.b?size=30" },
                    LastReplyer = new User { Id = 93, NameShow = "江" }
                },
                new ThreadInfo { Id = 53, FirstPostId = 77 },
                new ThreadInfo { Id = 54, FirstPostId = 78, Author = new User { Id = 83 } }
            }
        });

        var page = replies.Page;
        Assert.AreEqual((3, 10, 3, 24), (page.CurrentPage, page.PageSize, page.TotalPage, page.TotalCount));
        Assert.IsFalse(replies.HasMore);
        Assert.IsTrue(page.HasPrevious);
        Assert.AreEqual((16L, "茶"), (replies.Forum.Fid, replies.Forum.Fname));
        Assert.HasCount(4, replies);
        var first = replies[0];
        Assert.AreEqual((16UL, "茶", 51L, 75L, "春茶"), (first.Fid, first.Fname, first.Tid, first.Pid, first.Text));
        Assert.AreEqual((42, 65, true, false), (first.CreateTime, first.LastTime, first.IsGood, first.IsTop));
        Assert.AreEqual((81L, "林", "林", "lin", "tb.a"),
            (first.AuthorId, first.User.NickName, first.User.ShowName, first.User.LogName, first.User.Portrait));
        var last = first.LastReplyer;
        Assert.AreEqual((92L, "何", "何", "he"), (last.UserId, last.NickName, last.ShowName, last.LogName));
        Assert.IsTrue(replies[1].IsTop);
        Assert.AreEqual("王/tb.b", replies[1].User.LogName);
        Assert.AreEqual("93", replies[1].LastReplyer.LogName);
        Assert.AreEqual((0L, "", "0"), (replies[2].AuthorId, replies[2].User.ShowName, replies[2].User.LogName));
        Assert.AreEqual((0L, ""), (replies[2].LastReplyer.UserId, replies[2].LastReplyer.ShowName));
        Assert.AreEqual("83", replies[3].User.LogName);
    }

    [TestMethod]
    public void DeduplicationUsesFirstPostIdForThreadsAndUserIdWithinEachRole()
    {
        var first = new LastReplyerThread { Pid = 73, Tid = 12, Title = "旧标题" };
        var updated = new LastReplyerThread { Pid = 73, Tid = 18, Title = "新标题" };
        var other = new LastReplyerThread { Pid = 74, Tid = 12 };
        long[] ids = [73, 74];
        CollectionAssert.AreEqual(ids, new[] { first, updated, other }.Distinct().Select(row => row.Pid).ToArray());
        Assert.IsFalse(first.Equals(new ExactSearch { Pid = 73 }));

        var author = new LastReplyerUser { UserId = 8, UserName = "lin" };
        var replyer = new LastReplyer { UserId = 8, UserName = "lin" };
        Assert.IsFalse(author.Equals(replyer));
        Assert.IsFalse(replyer.Equals(author));
        Assert.AreNotEqual(author, new LastReplyerUser { UserId = 9, UserName = "lin" });
        Assert.AreNotEqual(replyer, new LastReplyer { UserId = 9, UserName = "lin" });
        Assert.IsTrue(new[] { author }.ToHashSet().Contains(new LastReplyerUser { UserId = 8, UserName = "wang" }));
        Assert.IsTrue(new[] { replyer }.ToHashSet().Contains(new LastReplyer { UserId = 8, UserName = "wang" }));
    }

    [TestMethod]
    public void ExactSearchSkipsNonPostsAndKeepsSparseRowsWithDefaults()
    {
        var results = ExactSearchesMapper.FromTbData(JObject.Parse("""
            {"post_list":[null,{},{"author":{}},{"content":null,"title":null,"fname":null,"author":{"name_show":null}}],
             "page":{}}
            """));

        Assert.HasCount(3, results);
        foreach (var row in results)
        {
            Assert.AreEqual(("", "", "", ""), (row.Title, row.Text, row.Fname, row.ShowName));
            Assert.AreEqual((0L, 0L, false, 0), (row.Tid, row.Pid, row.IsComment, row.CreateTime));
        }
        Assert.IsFalse(results.HasMore);
        Assert.IsFalse(results.Page.HasPrevious);
        var empty = ExactSearchesMapper.FromTbData(new JObject());
        Assert.IsEmpty(empty);
        Assert.AreEqual((0, 0, 0, 0),
            (empty.Page.CurrentPage, empty.Page.PageSize, empty.Page.TotalPage, empty.Page.TotalCount));
    }

    [TestMethod]
    public void SearchResultsDeduplicateByPostEvenWhenTitleOrThreadChanges()
    {
        var results = ExactSearchesMapper.FromTbData(JObject.Parse("""
            {"post_list":[
              {"pid":"5000000001","tid":77,"fname":"茶","content":"一楼","title":"春茶",
               "author":{"name_show":"林"},"is_floor":"1","time":120},
              {"pid":5000000001,"tid":78,"title":"新标题"},
              {"pid":5000000002,"tid":77,"is_floor":2}],
             "page":{"current_page":"2","page_size":3,"total_page":3,"total_count":8,"has_more":1,"has_prev":"1"}}
            """));

        Assert.HasCount(3, results);
        var post = results[0];
        Assert.AreEqual(("茶", "春茶", "一楼", "林"), (post.Fname, post.Title, post.Text, post.ShowName));
        Assert.AreEqual((5000000001L, 77L, 120, true), (post.Pid, post.Tid, post.CreateTime, post.IsComment));
        Assert.IsFalse(results[2].IsComment);
        Assert.IsFalse(post.Equals(new LastReplyerThread { Pid = 5000000001L }));
        long[] ids = [5000000001L, 5000000002L];
        CollectionAssert.AreEqual(ids, results.Distinct().Select(item => item.Pid).ToArray());
        var page = results.Page;
        Assert.AreEqual((2, 3, 3, 8), (page.CurrentPage, page.PageSize, page.TotalPage, page.TotalCount));
        Assert.IsTrue(results.HasMore);
        Assert.IsTrue(page.HasPrevious);
    }

    [TestMethod]
    public void SearchAndReplyContainersRejectMissingPageOrForum()
    {
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new ExactSearches([], null!)).ParamName);
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new LastReplyers([], null!, new())).ParamName);
        Assert.AreEqual("forum", Assert.ThrowsExactly<ArgumentNullException>(() => new LastReplyers([], new(), null!)).ParamName);
    }

    private static LastReplyers ReadReplies(ReplyData data) =>
        LastReplyersMapper.FromTbData(ReplyData.Parser.ParseFrom(data.ToByteArray()));
}
