#nullable enable
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Comment = AioTieba4DotNet.Models.Threads.Comment;
using Floor = PbFloorResIdl.Types.DataRes;
using PostPage = PbPageResIdl.Types.DataRes;
using SignPart = Post.Types.SignatureData.Types.SignatureContent;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class CommentModelTests
{
    [TestMethod]
    public void SkippedSecondWireItemStillSuppliesReplyIdWhileVisibleMentionIsRemoved()
    {
        var comment = MapComment(
            new() { Text = "回复 " }, new() { Type = 99, Uid = 81 },
            new() { Type = 2, Uid = 82, Text = "@被回复" }, new() { Text = " :正文" },
            new() { Type = 2, Uid = 83, Text = "@保留" }, new() { Text = "正文" });

        Assert.AreEqual(81L, comment.ReplyToId);
        Assert.AreEqual("正文@保留正文", comment.Text);
        var content = comment.Content;
        Assert.HasCount(3, content.Frags);
        Assert.HasCount(2, content.Texts);
        Assert.AreSame(content.Frags[0], content.Texts[0]);
        Assert.AreSame(content.Frags[1], content.Ats.Single());
        Assert.AreSame(content.Frags[2], content.Texts[1]);
        Assert.AreNotSame(content.Texts[0], content.Texts[1]);
        Assert.AreEqual("正文", content.Texts[0].ToDict()["text"]);
        Assert.AreEqual(83L, content.Ats[0].UserId);
        // 截断后新建的文本从 0 开始，后续片段保留收集时的下标。
        int[] indices = [0, 3, 4];
        CollectionAssert.AreEqual(indices, content.Frags.Select(fragment => fragment.Index).ToArray());
    }

    [TestMethod]
    public void LeadingSkippedItemShiftsWireIdAndSeparatorOnlyTextIsRemovedOnce()
    {
        var comment = MapComment(
            new() { Type = 34 }, new() { Text = "回复 ", Uid = 46 }, new() { Text = "作者", Uid = 47 },
            new() { Text = " :" }, new() { Text = " :保留" }, new() { Type = 2, Text = "@乙", Uid = 48 });

        Assert.AreEqual(46L, comment.ReplyToId);
        Assert.AreEqual(" :保留@乙", comment.Text);
        var content = comment.Content;
        Assert.HasCount(2, content.Frags);
        Assert.HasCount(1, content.Texts);
        Assert.HasCount(1, content.Ats);
        Assert.AreSame(content.Frags[0], content.Texts[0]);
        Assert.AreSame(content.Frags[1], content.Ats[0]);
        Assert.AreEqual(3, content.Texts[0].Index);
        Assert.AreEqual(4, content.Ats[0].Index);
    }

    [TestMethod]
    public void EmojiRecipientStaysInEmojiListAndTrimmingStopsAtNextMention()
    {
        var comment = MapComment(
            new() { Text = "回复 " }, new() { Type = 11, Text = "face", Uid = 62 },
            new() { Type = 2, Text = "@甲", Uid = 63 }, new() { Text = " :尾" });

        Assert.AreEqual(62L, comment.ReplyToId);
        Assert.AreEqual("@甲 :尾", comment.Text);
        var content = comment.Content;
        Assert.HasCount(2, content.Frags);
        Assert.AreEqual("face", content.Emojis.Single().Id);
        Assert.AreEqual(1, content.Emojis[0].Index);
        Assert.AreSame(content.Frags[0], content.Ats.Single());
        Assert.AreSame(content.Frags[1], content.Texts.Single());
        Assert.AreEqual(2, content.Ats[0].Index);
        Assert.AreEqual(3, content.Texts[0].Index);
    }

    [TestMethod]
    public void OnlyExactFirstTextFollowedByAVisibleRecipientStartsAReply()
    {
        var lone = MapComment(new() { Text = "回复 " }, new() { Type = 99, Uid = 51 });
        Assert.AreEqual(0L, lone.ReplyToId);
        Assert.AreEqual("回复 ", lone.Text);
        Assert.AreSame(lone.Content.Frags.Single(), lone.Content.Texts.Single());

        var mention = MapComment(new() { Type = 2, Text = "回复 " }, new() { Text = "原文", Uid = 52 });
        Assert.AreEqual(0L, mention.ReplyToId);
        Assert.AreEqual("回复 原文", mention.Text);
        Assert.AreSame(mention.Content.Frags[0], mention.Content.Ats.Single());

        var near = MapComment(new() { Text = "回复" }, new() { Type = 2, Text = "@甲", Uid = 53 });
        Assert.AreEqual(0L, near.ReplyToId);
        Assert.AreEqual("回复@甲", near.Text);
        Assert.AreSame(near.Content.Frags[1], near.Content.Ats.Single());
    }

    [TestMethod]
    public void ReplyCanEndAfterRecipientOrStartWithAnUntrimmedColon()
    {
        var empty = MapComment(new() { Text = "回复 " }, new() { Type = 2, Uid = 61 });
        Assert.AreEqual(61L, empty.ReplyToId);
        Assert.IsEmpty(empty.Text);
        Assert.IsEmpty(empty.Content.Frags);
        Assert.IsEmpty(empty.Content.Texts);
        Assert.IsEmpty(empty.Content.Ats);

        var untrimmed = MapComment(new() { Text = "回复 " }, new() { Uid = 62 }, new() { Text = ":正文" });
        Assert.AreEqual(62L, untrimmed.ReplyToId);
        Assert.AreEqual(":正文", untrimmed.Text);
        Assert.AreSame(untrimmed.Content.Frags.Single(), untrimmed.Content.Texts.Single());
        Assert.AreEqual(2, untrimmed.Content.Texts[0].Index);
    }

    [TestMethod]
    public void MissingCommentResponseOrParentMessagesYieldUsableEmptyContext()
    {
        foreach (var result in new[]
                 {
                     CommentsMapper.FromTbData(null),
                     CommentsMapper.FromTbData(Floor.Parser.ParseFrom(new Floor().ToByteArray()))
                 })
        {
            Assert.IsEmpty(result.Objs);
            Assert.IsFalse(result.HasMore);
            Assert.AreEqual(0, result.Page.CurrentPage);
            Assert.IsEmpty(result.Forum.Fname);
            Assert.IsEmpty(result.Post.Text);
            Assert.IsEmpty(result.Thread.Text);
            Assert.IsNull(result.Post.User);
            Assert.IsNull(result.Thread.User);
        }
    }

    [TestMethod]
    public void CommentPageUsesParentFloorAndThreadAuthorIdEvenWithoutAUser()
    {
        var input = new Floor
        {
            Forum = new() { Id = 101, Name = "摄影" }, Page = new() { HasMore = 1 },
            Thread = new() { Id = 202, AuthorId = 51 }, Post = new() { Id = 303, Tid = 999, Floor = 6, AuthorId = 52 },
            SubpostList =
            {
                new SubPostList
                {
                    Id = 401, AuthorId = 51, Time = 112, Floor = 87, Agree = new() { AgreeNum = 12, DisagreeNum = 3 }
                },
                new SubPostList { Id = 402, AuthorId = 52, Author = new() { Name = "层主" } }
            }
        };

        var result = CommentsMapper.FromTbData(Floor.Parser.ParseFrom(input.ToByteArray()));

        Assert.IsTrue(result.HasMore);
        Assert.AreEqual(101L, result.Thread.Fid);
        Assert.AreEqual("摄影", result.Thread.Fname);
        Assert.AreEqual(202L, result.Post.Tid);
        Assert.AreEqual(101L, result.Post.Fid);
        Assert.AreEqual("摄影", result.Post.Fname);
        Assert.HasCount(2, result.Objs);
        var first = result.Objs[0];
        Assert.AreEqual(401L, first.Pid);
        Assert.AreEqual(101L, first.Fid);
        Assert.AreEqual("摄影", first.Fname);
        Assert.AreEqual(202L, first.Tid);
        Assert.AreEqual(303L, first.Ppid);
        Assert.AreEqual(6u, first.Floor);
        Assert.AreEqual(112u, first.CreateTime);
        Assert.AreEqual(12L, first.Agree);
        Assert.AreEqual(3L, first.Disagree);
        Assert.IsTrue(first.IsThreadAuthor);
        Assert.IsNull(first.User);
        Assert.IsFalse(result.Objs[1].IsThreadAuthor);
        Assert.AreEqual("层主", result.Objs[1].User!.ShowName);
    }

    [TestMethod]
    public void PostPreviewSharesResolvedAuthorsAndKeepsUnlistedEmbeddedUsers()
    {
        var input = new PostPage
        {
            Forum = new() { Id = 13, Name = "海边" }, Page = new() { HasMore = 1 },
            Thread = new() { Id = 23, AuthorId = 7, Author = new() { Name = "旧名" } },
            UserList = { new User { Id = 7, Name = "楼主" } },
            PostList =
            {
                new Post
                {
                    Id = 31, Tid = 99, AuthorId = 8, Author = new() { Name = "层主" }, Floor = 4, SubPostNumber = 5,
                    Content = { new PbContent { Text = "正文" } }, Agree = new() { AgreeNum = 6, DisagreeNum = 2 },
                    Signature = new()
                    {
                        Content =
                        {
                            new SignPart { Text = "签" }, new SignPart { Type = 1, Text = "跳过" }, new SignPart { Text = "名" }
                        }
                    },
                    SubPostList = new()
                    {
                        SubPostList =
                        {
                            new SubPostList { AuthorId = 7, Author = new() { Name = "内嵌" } },
                            new SubPostList { AuthorId = 9, Author = new() { Name = "访客" } }
                        }
                    }
                },
                new Post { AuthorId = 7, Content = { new PbContent { Text = "无签名" } } }
            }
        };

        var posts = PostsMapper.FromTbData(PostPage.Parser.ParseFrom(input.ToByteArray()));

        Assert.IsTrue(posts.HasMore);
        Assert.AreEqual("楼主", posts.Thread.User!.ShowName);
        var post = posts.Objs[0];
        Assert.AreEqual("层主", post.User!.ShowName);
        Assert.IsFalse(post.IsThreadAuthor);
        Assert.AreEqual(23L, post.Tid);
        Assert.AreEqual("正文\n签名", post.Text);
        Assert.AreEqual(6L, post.Agree);
        Assert.AreEqual(2L, post.Disagree);
        Assert.AreEqual(5u, post.ReplyNum);
        Assert.HasCount(2, post.Comments);
        var preview = post.Comments[0];
        Assert.AreEqual(13L, preview.Fid);
        Assert.AreEqual("海边", preview.Fname);
        Assert.AreEqual(23L, preview.Tid);
        Assert.AreEqual(31L, preview.Ppid);
        Assert.AreEqual(4u, preview.Floor);
        Assert.IsTrue(preview.IsThreadAuthor);
        Assert.AreSame(posts.Thread.User, preview.User);
        Assert.IsFalse(post.Comments[1].IsThreadAuthor);
        Assert.AreEqual("访客", post.Comments[1].User!.ShowName);
        var other = posts.Objs[1];
        Assert.IsTrue(other.IsThreadAuthor);
        Assert.AreSame(posts.Thread.User, other.User);
        Assert.AreEqual("无签名", other.Text);
        Assert.IsEmpty(other.Comments);
    }

    private static Comment MapComment(params PbContent[] fragments)
    {
        var comment = new SubPostList { Content = { fragments } };
        return CommentMapper.FromTbData(SubPostList.Parser.ParseFrom(comment.ToByteArray()));
    }
}
