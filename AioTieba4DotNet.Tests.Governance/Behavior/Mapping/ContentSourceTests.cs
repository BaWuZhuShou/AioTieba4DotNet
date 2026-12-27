#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Contents;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Origin = ThreadInfo.Types.OriginThreadInfo;
using History = PostInfoList.Types.PostInfoContent;
using Summary = PostInfoList.Types.PostInfoContent.Types.Abstract;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

// 记录当前 .NET 行为。类型 2、4 与上游的差异见 docs/related/parity.md。
[TestClass]
public sealed class ContentSourceTests
{
    [TestMethod]
    public void CurrentThreadClassificationIsNotUpstreamParity()
    {
        var thread = new ThreadInfo
        {
            FirstPostContent = { new PbContent { Type = 2, Uid = 7 }, new PbContent { Type = 4 }, new PbContent { Type = 11 } }
        };

        var content = ContentMapper.FromTbData(thread);

        Assert.AreSame(content.Frags[0], content.Ats.Single());
        Assert.AreSame(content.Frags[1], content.Texts.Single());
        Assert.AreSame(content.Frags[2], content.Emojis.Single());
        int[] expectedIndices = [0, 1, 2];
        CollectionAssert.AreEqual(expectedIndices, content.Frags.Select(f => f.Index).ToArray());
        Assert.AreEqual(7L, content.Ats[0].UserId);
        Assert.AreEqual("4", content.Ats[0].ToDict()["type"]);
        Assert.AreEqual("0", content.Texts[0].ToDict()["type"]);
        Assert.AreEqual("2", content.Emojis[0].ToDict()["type"]);
    }

    [TestMethod]
    public void HistoryTreatsTypeTwoAsEmoji()
    {
        var history = new History { PostContent = { new Summary { Type = 2 } } };

        Assert.HasCount(1, ContentMapper.FromTbData(history).Emojis);
        Assert.IsEmpty(ContentMapper.FromTbData(history).Ats);
    }

    [TestMethod]
    public void MissingThreadPostOrCommentHasMediaPlaceholdersOutsideFragments()
    {
        foreach (var content in new[]
                 {
                     ThreadMapper.FromTbData(null).Content,
                     PostMapper.FromTbData(null).Content,
                     CommentMapper.FromTbData(null).Content
                 })
        {
            AssertNoFragments(content);
            Assert.IsNotNull(content.Video);
            Assert.IsNotNull(content.Voice);
            Assert.IsFalse(content.Video.IsValid());
            Assert.IsFalse(content.Voice.IsValid());
        }
    }

    [TestMethod]
    public void RequiredSourcesAndNullPostElementsStillFailOnDereference()
    {
        Assert.ThrowsExactly<NullReferenceException>(() => ContentMapper.FromTbData((Origin)null!));
        Assert.ThrowsExactly<NullReferenceException>(() => ContentMapper.FromTbData((History)null!));
        Assert.ThrowsExactly<NullReferenceException>(() => ContentMapper.FromTbData((PostInfoList)null!));
        Assert.ThrowsExactly<NullReferenceException>(() => ContentMapper.FromTbData(new PbContent[] { null! }));
    }

    [TestMethod]
    public void EmptyCollectionsHaveNoMediaForAnySource()
    {
        foreach (var content in new[]
                 {
                     ThreadMapper.FromTbData(new ThreadInfo()).Content,
                     ShareThreadMapper.FromTbData(new Origin()).Content,
                     UserPostMapper.FromTbData(new History()).Contents,
                     UserThreadMapper.FromTbData(new PostInfoList()).Contents,
                     PostMapper.FromTbData(new Post()).Content,
                     CommentMapper.FromTbData(new SubPostList()).Content
                 })
        {
            AssertNoFragments(content);
            Assert.IsNull(content.Video);
            Assert.IsNull(content.Voice);
        }
    }

    [TestMethod]
    public void CurrentPbContentCategoriesShareReferencesAndKeepRepeatedMentions()
    {
        var mention = new PbContent { Type = 2, Uid = 7, Text = "@甲" };
        PbContent[] input =
        [
            new() { Type = 0, Text = "甲" }, mention, new() { Type = 4, Text = "乙" },
            new() { Type = 11, Text = "face", C = "笑" }, new() { Type = 1, Text = "站点", Link = "https://a.test/" },
            new() { Type = 3, CdnSrc = "small" }, new() { Type = 20, CdnSrc = "large" },
            new() { Type = 9, Text = "9" }, new() { Type = 18, Text = "18" },
            new() { Type = 27, Text = "27" }, new() { Type = 44, Text = "44" },
            Plus(35, "一"), Plus(36, "二"), Plus(37, "三"), mention
        ];

        foreach (var content in new[]
                 {
                     ThreadMapper.FromTbData(new ThreadInfo { FirstPostContent = { input } }).Content,
                     ShareThreadMapper.FromTbData(new Origin { Content = { input } }).Content,
                     UserThreadMapper.FromTbData(new PostInfoList { FirstPostContent = { input } }).Contents,
                     PostMapper.FromTbData(new Post { Content = { input } }).Content,
                     CommentMapper.FromTbData(new SubPostList { Content = { input } }).Content
                 })
        {
            Assert.AreEqual("甲@甲乙https://a.test/9182744一二三@甲", content.Text);
            AssertOrder(content, 15);
            AssertCategory(content, content.Texts, 0, 2, 7, 8, 9, 10);
            AssertCategory(content, content.Ats, 1, 14);
            Assert.AreNotSame(content.Ats[0], content.Ats[1]);
            AssertCategory(content, content.Emojis, 3);
            Assert.AreEqual("笑", content.Emojis[0].Desc);
            AssertCategory(content, content.Links, 4);
            AssertCategory(content, content.Images, 5, 6);
            AssertCategory(content, content.TiebaPluses, 11, 12, 13);
        }
    }

    [TestMethod]
    public void MissingOrInvalidPlusStillThrowsAtMappingTime()
    {
        Assert.ThrowsExactly<NullReferenceException>(() =>
            ContentMapper.FromTbData(new ThreadInfo { FirstPostContent = { new PbContent { Type = 35 } } }));
        var invalid = Plus(37, "无效");
        invalid.TiebaplusInfo.JumpUrl = "relative";
        Assert.ThrowsExactly<UriFormatException>(() =>
            ContentMapper.FromTbData(new Origin { Content = { invalid } }));
    }

    [TestMethod]
    public void ThreadSkipsInlineMediaButShareKeepsInlineVoiceBeforeAppendedMedia()
    {
        PbContent[] input =
        [
            new() { Type = 10, VoiceMd5 = "inline", DuringTime = 1999 },
            new() { Type = 5, Link = "skip" }, new() { Type = 34 }, new() { Type = 0, Text = "正文" },
            new() { Type = 99 }
        ];
        var video = new VideoInfo { VideoUrl = "append", VideoWidth = 0 };
        var voice = new Voice { VoiceMd5 = "first", DuringTime = 2999 };
        var thread = new ThreadInfo
        {
            FirstPostContent = { input }, VideoInfo = video, VoiceInfo = { voice, new Voice() }
        };
        var origin = new Origin
        {
            Content = { input }, VideoInfo = video, VoiceInfo = { voice, new Voice() }, Media = { new Media() }
        };

        var current = MapWithDiagnostics(() => ThreadMapper.FromTbData(thread).Content, 99);
        var shared = MapWithDiagnostics(() => ShareThreadMapper.FromTbData(origin).Content, 99);

        AssertOrder(current, 3);
        AssertCategory(current, current.Texts, 0);
        AssertOrder(shared, 4);
        AssertVoice(shared.Frags[0], "inline", 1);
        AssertCategory(shared, shared.Texts, 1);
        foreach (var content in new[] { current, shared })
        {
            Assert.AreEqual("正文", content.Text);
            Assert.AreSame(content.Frags[^2], content.Video);
            Assert.AreEqual("append", content.Video!.Src);
            Assert.AreSame(content.Frags[^1], content.Voice);
            AssertVoice(content.Frags[^1], "first", 2);
        }
    }

    [TestMethod]
    public void TypeAndVoiceConversionsRespectLibraryOverflowSettings()
    {
        var negative = new History { PostContent = { new Summary { Type = -1 } } };
        var large = new History { PostContent = { new Summary { Type = 10, DuringTime = "3e12" } } };
        var inline = new[] { new PbContent { Type = 10, DuringTime = uint.MaxValue } };

        // 库项目只在 Release 开启 CheckForOverflowUnderflow。
#if DEBUG
        AssertNoFragments(MapWithDiagnostics(() => ContentMapper.FromTbData(negative), uint.MaxValue));
        Assert.AreEqual(int.MaxValue, ContentMapper.FromTbData(large).Voice!.Duration);
        Assert.AreEqual(0, ContentMapper.FromTbData(inline).Voice!.Duration);
#else
        Assert.ThrowsExactly<OverflowException>(() => ContentMapper.FromTbData(negative));
        Assert.ThrowsExactly<OverflowException>(() => ContentMapper.FromTbData(large));
        Assert.ThrowsExactly<OverflowException>(() => ContentMapper.FromTbData(inline));
#endif
    }

    [TestMethod]
    public void HistorySummaryKeepsTextEmojiAndVoiceButReportsOtherTypes()
    {
        var history = new History
        {
            PostContent =
            {
                new Summary { Type = 0, Text = "甲" }, new Summary { Type = 2, Text = "face" },
                new Summary { Type = 4, Text = "乙" }, new Summary { Type = 11, Text = "other" },
                new Summary { Type = 1, Link = "https://a.test/" }, new Summary { Type = 3 },
                new Summary { Type = 5 }, new Summary { Type = 34 }, new Summary { Type = 35 },
                new Summary { Type = 99 }, new Summary { Type = 9, Text = "9" }, new Summary { Type = 18, Text = "18" },
                new Summary { Type = 27, Text = "27" }, new Summary { Type = 44, Text = "44" },
                new Summary { Type = 10, VoiceMd5 = "invalid", DuringTime = "?" },
                new Summary { Type = 10, VoiceMd5 = "last", DuringTime = "2999e0" }
            }
        };

        var content = MapWithDiagnostics(() => UserPostMapper.FromTbData(history).Contents, 3, 5, 34, 35, 99);

        AssertOrder(content, 11);
        AssertCategory(content, content.Texts, 0, 2, 5, 6, 7, 8);
        AssertCategory(content, content.Emojis, 1, 3);
        Assert.AreEqual("face", content.Emojis[0].Id);
        Assert.AreEqual("", content.Emojis[0].Desc);
        AssertCategory(content, content.Links, 4);
        Assert.AreEqual("甲乙https://a.test/9182744", content.Text);
        AssertVoice(content.Frags[9], "invalid", 0);
        AssertVoice(content.Frags[10], "last", 2);
        Assert.AreSame(content.Frags[10], content.Voice);
        Assert.IsNull(content.Video);
        Assert.IsEmpty(content.Ats);
        Assert.IsEmpty(content.Images);
        Assert.IsEmpty(content.TiebaPluses);
    }

    [TestMethod]
    public void FullHistoryAppendsNonVideoImagesThenWideVideoAndFirstVoiceAfterInlineMedia()
    {
        var history = new PostInfoList
        {
            FirstPostContent =
            {
                new PbContent { Type = 2, Uid = 7, Text = "@甲" }, new PbContent { Type = 99 },
                new PbContent { Type = 10, VoiceMd5 = "inline", DuringTime = 1999 },
                new PbContent { Type = 5, Link = "inline-video" }, new PbContent { Type = 3, CdnSrc = "inline-img" }
            },
            Media = { new Media { SmallPic = "first" }, new Media { Type = 5 }, new Media { Type = 8, SmallPic = "last" } },
            VideoInfo = new VideoInfo { VideoWidth = 1, VideoUrl = "appended" },
            VoiceInfo = { new Voice { VoiceMd5 = "first", DuringTime = 3999 }, new Voice() }
        };

        var content = MapWithDiagnostics(() => UserThreadMapper.FromTbData(history).Contents);

        AssertOrder(content, 8);
        AssertCategory(content, content.Ats, 0);
        Assert.AreEqual("@甲", content.Text);
        AssertVoice(content.Frags[1], "inline", 1);
        Assert.AreEqual("inline-video", Assert.IsInstanceOfType<FragVideo>(content.Frags[2]).Src);
        AssertCategory(content, content.Images, 3, 4, 5);
        string[] expectedImages = ["inline-img", "first", "last"];
        CollectionAssert.AreEqual(expectedImages, content.Images.Select(i => i.Src).ToArray());
        Assert.AreSame(content.Frags[6], content.Video);
        Assert.AreEqual("appended", content.Video!.Src);
        Assert.AreSame(content.Frags[7], content.Voice);
        AssertVoice(content.Frags[7], "first", 3);
    }

    [TestMethod]
    public void PostsCommentsAndFullHistoryKeepLastInlineMediaAndSilentlySkipUnknownTypes()
    {
        PbContent[] input =
        [
            new() { Type = 5, Link = "one" }, new() { Type = 10, VoiceMd5 = "first", DuringTime = 1999 },
            new() { Type = 34 }, new() { Type = 99 }, new() { Type = 5, Link = "two", DuringTime = 3210 },
            new() { Type = 10, VoiceMd5 = "last", DuringTime = 2456 }
        ];

        foreach (var content in new[]
                 {
                     MapWithDiagnostics(() => PostMapper.FromTbData(new Post { Content = { input } }).Content),
                     MapWithDiagnostics(() => CommentMapper.FromTbData(new SubPostList { Content = { input } }).Content),
                     MapWithDiagnostics(() => UserThreadMapper.FromTbData(new PostInfoList
                     {
                         FirstPostContent = { input }, VideoInfo = new VideoInfo { VideoWidth = 0 }
                     }).Contents)
                 })
        {
            AssertOrder(content, 4);
            Assert.AreEqual("one", Assert.IsInstanceOfType<FragVideo>(content.Frags[0]).Src);
            AssertVoice(content.Frags[1], "first", 1);
            Assert.AreSame(content.Frags[2], content.Video);
            Assert.AreEqual("two", content.Video!.Src);
            Assert.AreEqual(3210u, content.Video.Duration);
            Assert.AreSame(content.Frags[3], content.Voice);
            AssertVoice(content.Frags[3], "last", 2);
        }
    }

    [TestMethod]
    public void CollectorKeepsOriginalFragmentsEvenWithoutADedicatedCategory()
    {
        var collector = new ContentCollector();
        var mention = new FragAt { Text = "@甲" };
        var item = new FragItem { Text = "商品" };

        collector.Add(mention);
        collector.Add(item);
        var content = collector.Complete();

        Assert.AreEqual("@甲商品", content.Text);
        AssertOrder(content, 2);
        Assert.AreSame(mention, content.Frags[0]);
        Assert.AreSame(item, content.Frags[1]);
        Assert.AreSame(mention, content.Ats.Single());
        Assert.IsEmpty(content.Texts);
    }

    private static PbContent Plus(uint type, string text) => new()
    {
        Type = type, TiebaplusInfo = new PbContent.Types.TiebaPlusInfo { Desc = text, JumpUrl = "https://a.test/" }
    };

    private static Content MapWithDiagnostics(Func<Content> map, params uint[] unknownTypes)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var original = Console.Out;
        Content result;
        try
        {
            Console.SetOut(output);
            result = map();
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.AreEqual(string.Concat(unknownTypes.Select(t => $"Unknown fragment type. type: {t}{Environment.NewLine}")),
            output.ToString());
        return result;
    }

    private static void AssertNoFragments(Content content)
    {
        Assert.IsEmpty(content.Frags);
        Assert.IsEmpty(content.Texts);
        Assert.IsEmpty(content.Ats);
        Assert.IsEmpty(content.Emojis);
        Assert.IsEmpty(content.Images);
        Assert.IsEmpty(content.TiebaPluses);
        Assert.IsEmpty(content.Links);
        Assert.AreEqual("", content.Text);
    }

    private static void AssertVoice(IFrag fragment, string md5, int seconds)
    {
        var voice = Assert.IsInstanceOfType<FragVoice>(fragment);
        Assert.AreEqual(md5, voice.Md5);
        Assert.AreEqual(seconds, voice.Duration);
    }

    private static void AssertOrder(Content content, int count)
    {
        Assert.HasCount(count, content.Frags);
        CollectionAssert.AreEqual(Enumerable.Range(0, count).ToArray(), content.Frags.Select(f => f.Index).ToArray());
    }

    private static void AssertCategory(Content content, IReadOnlyList<IFrag> category, params int[] indices)
    {
        Assert.HasCount(indices.Length, category);
        for (var i = 0; i < indices.Length; i++)
            Assert.AreSame(content.Frags[indices[i]], category[i]);
    }
}
