#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Users;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using History = UserPostResIdl.Types.DataRes;
using HistoryPost = PostInfoList.Types.PostInfoContent;
using Replies = ReplyMeResIdl.Types.DataRes;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class UserActivityModelTests
{
    [TestMethod]
    public void MentionsKeepIndependentFloorAndFirstPostFlagsAndDefaultMissingFields()
    {
        var mentions = AtMessagesMapper.FromTbData(JObject.Parse("""
            {"at_list":[
              {"content":"楼中楼","fname":"摄影","thread_id":5000000001,"post_id":5000000002,
               "replyer":{"id":13},"is_floor":1,"is_first_post":2,"time":305},
              {"content":"首帖","is_floor":2,"is_first_post":1},
              null,
              {}
            ]}
            """));

        Assert.HasCount(3, mentions);
        var floor = mentions[0];
        Assert.AreEqual(("楼中楼", "摄影", 5000000001L, 5000000002L, 305L),
            (floor.Content, floor.Fname, floor.ThreadId, floor.PostId, floor.Time));
        Assert.AreEqual(13L, floor.Replyer?.UserId);
        Assert.IsTrue(floor.IsFloor);
        Assert.IsFalse(floor.IsFirstPost);
        Assert.AreEqual(("首帖", false, true), (mentions[1].Content, mentions[1].IsFloor, mentions[1].IsFirstPost));
        var empty = mentions[2];
        Assert.IsEmpty(empty.Content);
        Assert.IsEmpty(empty.Fname);
        Assert.IsNull(empty.Replyer);
        Assert.AreEqual((0L, 0L, 0L, false, false),
            (empty.ThreadId, empty.PostId, empty.Time, empty.IsFloor, empty.IsFirstPost));
        Assert.AreEqual((0, 0, false, false),
            (mentions.Page.CurrentPage, mentions.Page.TotalPage, mentions.Page.HasMore, mentions.Page.HasPrevious));
    }

    [TestMethod]
    public void InvalidMentionIdIsNotSilentlyReplacedWithZero()
    {
        Assert.ThrowsExactly<FormatException>(() =>
            AtMessagesMapper.FromTbData(JObject.Parse("""{"at_list":[{"thread_id":"?"}]}""")));
    }

    [TestMethod]
    public void RepliesWithoutAPageDistinguishTheThreeUsersAndTheQuotedPost()
    {
        var data = new Replies
        {
            ReplyList =
            {
                new Replies.Types.ReplyList
                {
                    Content = "新回复", QuoteContent = "引用", Fname = "园艺", Time = 79,
                    ThreadId = 31, PostId = 32, QuotePid = 33, IsFloor = 1,
                    Replyer = new User { Id = 41 }, QuoteUser = new User { Id = 42 },
                    ThreadAuthorUser = new User { Id = 43 }
                },
                new Replies.Types.ReplyList { IsFloor = 2 }
            }
        };

        var replies = ReplyMessagesMapper.FromTbData(Replies.Parser.ParseFrom(data.ToByteArray()));

        Assert.HasCount(2, replies);
        var reply = replies[0];
        Assert.AreEqual(("新回复", "园艺", 79L), (reply.Content, reply.Fname, reply.Time));
        Assert.AreEqual((31L, 32L, 33L), (reply.ThreadId, reply.PostId, reply.QuotePostId));
        Assert.AreEqual(41L, reply.Replyer?.UserId);
        Assert.AreEqual(42L, reply.QuoteUser?.UserId);
        Assert.AreEqual(43L, reply.ThreadAuthorUser?.UserId);
        Assert.IsTrue(reply.IsFloor);
        Assert.IsFalse(replies[1].IsFloor);
        Assert.AreEqual((0, 0, false, false),
            (replies.Page.CurrentPage, replies.Page.TotalPage, replies.Page.HasMore, replies.Page.HasPrevious));
    }

    [TestMethod]
    public void EmptyThreadHistoryDoesNotRequireAnAuthor()
    {
        Assert.IsEmpty(UserThreadsMapper.FromTbData(History.Parser.ParseFrom(new History().ToByteArray())));
    }

    [TestMethod]
    public void ThreadsShareTheFirstAuthorButKeepTheirOwnTitlesTypesAndCounts()
    {
        var data = new History
        {
            PostList =
            {
                new PostInfoList
                {
                    UserId = 17, UserName = "甲", ForumId = 21, ForumName = "种植", ThreadId = 22, PostId = 23,
                    Title = "求助", FirstPostContent = { new PbContent { Text = "怎么浇水？" } }, ThreadType = 71,
                    Agree = new Agree { AgreeNum = 13, DisagreeNum = 4 }, CreateTime = 55,
                    FreqNum = 126, ReplyNum = 9, ShareNum = 2
                },
                new PostInfoList
                {
                    UserId = 18, UserName = "乙", ThreadId = 24, ThreadType = 72,
                    FirstPostContent = { new PbContent { Text = "日常" } }
                }
            }
        };

        var threads = UserThreadsMapper.FromTbData(History.Parser.ParseFrom(data.ToByteArray()));

        Assert.HasCount(2, threads);
        var first = threads[0];
        var second = threads[1];
        Assert.IsNotNull(first.User);
        Assert.AreEqual((17L, "甲"), (first.User.UserId, first.User.UserName));
        Assert.AreSame(first.User, second.User);
        Assert.AreEqual((21L, "种植", 22L, 23L, 55), (first.Fid, first.Fname, first.Tid, first.Pid, first.CreateTime));
        Assert.AreEqual((126, 9, 2), (first.ViewNum, first.ReplyNum, first.ShareNum));
        Assert.AreEqual((13L, 4L), (first.Agree, first.Disagree));
        Assert.AreEqual((0L, 0L), (second.Agree, second.Disagree));
        Assert.AreEqual((71, true, "求助\n怎么浇水？"), (first.Type, first.IsHelp, first.Text));
        Assert.AreEqual((72, false, "日常"), (second.Type, second.IsHelp, second.Text));

        var reversed = new UserThreads(threads.Reverse());
        Assert.HasCount(2, reversed);
        Assert.AreEqual((24L, 22L), (reversed[0].Tid, reversed[1].Tid));
    }

    [TestMethod]
    public void RegroupedPostHistoryKeepsTheSelectedCommentAndItsThreadContext()
    {
        var data = new History
        {
            PostList =
            {
                new PostInfoList
                {
                    UserId = 44, UserName = "读者", ForumId = 51, ThreadId = 52,
                    Content =
                    {
                        new HistoryPost { PostId = 53 },
                        new HistoryPost
                        {
                            PostId = 54, PostType = 1, CreateTime = 55,
                            PostContent = { new HistoryPost.Types.Abstract { Text = "追问" } }
                        }
                    }
                }
            }
        };
        var history = UserPostGroupsMapper.FromTbData(History.Parser.ParseFrom(data.ToByteArray()));

        var comments = new UserPostGroups(history.Select(posts =>
            new UserPosts(posts.Where(post => post.IsComment), posts.Fid, posts.Tid)));

        var group = comments.Single();
        Assert.AreEqual((51L, 52L), (group.Fid, group.Tid));
        var comment = group.Single();
        Assert.AreEqual(54L, comment.Pid);
        Assert.AreEqual(53L, history[0][0].Pid);
        Assert.AreSame(history[0][0].User, comment.User);
        Assert.AreEqual(44L, comment.User?.UserId);
        var description = comment.ToString();
        Assert.Contains("Contents: Text: 追问", description);
        Assert.Contains("Fid: 51, Tid: 52, Pid: 54, IsComment: True, User: 读者, CreateTime: 55", description);
    }
}
