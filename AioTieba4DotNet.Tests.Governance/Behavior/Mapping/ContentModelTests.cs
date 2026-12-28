#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Contents;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Summary = PostInfoList.Types.PostInfoContent.Types.Abstract;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class ContentModelTests
{
    [TestMethod]
    public void MixedContentKeepsOrdinal()
    {
        // 沿用 .NET 楼层分类，2 是提及，4 是文本。导出时仍按各模型的类型编号。
        var post = new Post
        {
            Content =
            {
                new PbContent { Type = 4, Text = "请" },
                new PbContent { Type = 99999, Text = "略过" },
                new PbContent { Type = 2, Text = "@甲", Uid = 5000000001 },
                new PbContent { Type = 11, Text = "face", C = "笑" },
                new PbContent { Type = 0, Text = "看" }
            }
        };

        var content = PostMapper.FromTbData(Post.Parser.ParseFrom(post.ToByteArray())).Content;

        Assert.AreEqual("请@甲看", content.Text);
        Assert.HasCount(4, content.Frags);
        Assert.AreSame(content.Texts[0], content.Frags[0]);
        Assert.AreSame(content.Ats.Single(), content.Frags[1]);
        Assert.AreSame(content.Emojis.Single(), content.Frags[2]);
        Assert.AreSame(content.Texts[1], content.Frags[3]);
        int[] positions = [0, 1, 2, 3];
        CollectionAssert.AreEqual(positions, content.Frags.Select(f => f.Index).ToArray());
        Assert.AreEqual("0", new FragText().ToDict()["type"]);
        AssertExport(content.Frags[0], ("type", "0"), ("text", "请"));
        AssertExport(content.Frags[1], ("type", "4"), ("uid", 5000000001L), ("text", "@甲"));
        AssertExport(content.Frags[2], ("type", "2"), ("text", "face"));
        Assert.AreEqual("Text: 请@甲看, Emojis: [FragEmoji Id: face, Desc: 笑], Ats: [FragAt Text: @甲, UserId: 5000000001], " +
                        "Frags: [FragText Text: 请, FragAt Text: @甲, UserId: 5000000001, FragEmoji Id: face, Desc: 笑, FragText Text: 看]",
            content.ToString());
    }

    [TestMethod]
    public void ReusingFragmentsDoesNotRenumberThemOnReadOrSerialization()
    {
        var recovered = RecoverContentMapper.FromTbData(JObject.Parse("""
            {"content_detail":[{"type":1,"value":"甲"}],"all_pics":[{"url":"image"}]}
            """));
        var manual = new Content { Frags = { recovered.Images.Single(), recovered.Texts.Single() } };

        Assert.AreEqual("Text: ", new Content().ToString());
        Assert.AreEqual("甲", manual.Text);
        var json = JObject.FromObject(manual);
        Assert.AreEqual(1, (int)json["Frags"]![0]!["Index"]!);
        Assert.AreEqual(0, (int)json["Frags"]![1]!["Index"]!);
        Assert.AreEqual(1, manual.Frags[0].Index);
        Assert.AreEqual(0, manual.Frags[1].Index);
    }

    [TestMethod]
    public void ExplicitUnknownAndItemFragmentsContributeTextButOnlyUnknownExportsItsRawType()
    {
        var input = new PbContent { Text = "另一个标题", Item = new() { ItemName = "书" } };
        var item = FragItemMapper.FromTbData(PbContent.Parser.ParseFrom(input.ToByteArray()));
        var unknown = new FragUnknown { Type = "007x", Text = "签" };
        var content = new Content { Frags = { item, unknown } };

        Assert.AreEqual("书签", content.Text);
        Assert.IsEmpty(item.ToDict());
        AssertExport(unknown, ("type", "007x"), ("text", "签"));
        AssertExport(new FragUnknown(), ("type", ""), ("text", ""));
        Assert.AreEqual("Text: 书签, Frags: [FragItem Text: 书, FragUnknown Type: 007x, Text: 签]", content.ToString());
        Assert.ThrowsExactly<NullReferenceException>(() => FragItemMapper.FromTbData(new PbContent()));
    }

    [TestMethod]
    [DataRow("0123456789abcdef0123456789abcdef.jpg", "0123456789abcdef0123456789abcdef",
        "fedcba9876543210fedcba9876543210.jpg", "fedcba9876543210fedcba9876543210")]
    [DataRow("0123456789abcdef0123456789abcde.jpg", "", "fedcba9876543210fedcba987654321.jpg", "")]
    [DataRow("0123456789ABCDEF0123456789ABCDEF.jpg", "", "FEDCBA9876543210FEDCBA9876543210.jpg", "")]
    public void InlineAndAttachedImagesUseTheSmallUrlForHashAndExport(string inlineFile, string inlineHash,
        string attachedFile, string attachedHash)
    {
        var inline = "https://a.test/" + inlineFile;
        var attached = "https://b.test/" + attachedFile;
        var input = new PostInfoList
        {
            FirstPostContent =
            {
                new PbContent
                {
                    Type = 3, CdnSrc = inline, BigCdnSrc = "big", OriginSrc = "original", OriginSize = 910, Bsize = "32,48"
                }
            },
            Media =
            {
                new Media { SmallPic = attached, BigPic = "large", OriginPic = "full", OriginSize = 812, Width = 72, Height = 96 }
            }
        };

        var content = ContentMapper.FromTbData(PostInfoList.Parser.ParseFrom(input.ToByteArray()));

        Assert.HasCount(2, content.Images);
        Assert.HasCount(2, content.Frags);
        Assert.AreSame(content.Frags[0], content.Images[0]);
        Assert.AreSame(content.Frags[1], content.Images[1]);
        Assert.AreEqual(inlineHash, content.Images[0].Hash);
        Assert.AreEqual(attachedHash, content.Images[1].Hash);
        AssertExport(content.Images[0], ("type", "3"), ("src", inline), ("origin_src", "original"),
            ("show_width", 32), ("show_height", 48));
        AssertExport(content.Images[1], ("type", "3"), ("src", attached), ("origin_src", "full"),
            ("show_width", 72), ("show_height", 96));
        var pair = $"FragImage Src: {inline}, BigSrc: big, OriginSrc: original, OriginSize: 910, " +
                   $"ShowWidth: 32, ShowHeight: 48, Hash: {inlineHash}, " +
                   $"FragImage Src: {attached}, BigSrc: large, OriginSrc: full, OriginSize: 812, " +
                   $"ShowWidth: 72, ShowHeight: 96, Hash: {attachedHash}";
        Assert.AreEqual($"Text: , Images: [{pair}], Frags: [{pair}]", content.ToString());
    }

    [TestMethod]
    public void ManualImageKeepsCallerHashIndependentOfSource()
    {
        const string src = "https://a.test/0123456789abcdef0123456789abcdef.jpg";
        var image = new FragImage { Src = src, Hash = "provided" };

        Assert.AreEqual("", new FragImage { Src = src }.Hash);
        Assert.AreEqual("provided", (string?)JObject.FromObject(image)["Hash"]);
        Assert.IsFalse(image.ToDict().ContainsKey("hash"));
    }

    [TestMethod]
    [DataRow("96", 0, 0)]
    [DataRow("bad,72", 0, 72)]
    [DataRow("96,?", 96, 0)]
    [DataRow("96,72,24", 96, 72)]
    public void InlineImageNeedsAPairThenParsesEachDimensionIndependently(string size, int width, int height)
    {
        var input = new PbContent { Type = 20, Bsize = size };

        var image = FragImageMapper.FromTbData(PbContent.Parser.ParseFrom(input.ToByteArray()));

        Assert.AreEqual(width, image.ShowWidth);
        Assert.AreEqual(height, image.ShowHeight);
    }

    [TestMethod]
    public void ExternalLinkResolvesTheTargetButExportsTheOriginalUri()
    {
        const string raw = "https://a.test/mo/q/checkurl?url=https%3A%2F%2Fb.test%2Fp%3Fa%3D1%26b%3D2";
        var input = new PbContent { Type = 1, Link = raw, Text = "站点" };

        var link = FragLinkMapper.FromTbData(PbContent.Parser.ParseFrom(input.ToByteArray()));

        Assert.IsTrue(link.IsExternal);
        Assert.AreEqual("https://b.test/p?a=1&b=2", link.Url.AbsoluteUri);
        AssertExport(link, ("type", "1"), ("link", new Uri(raw)), ("text", raw));
    }

    [TestMethod]
    [DataRow("https://a.test/p?url=https://b.test/", false)]
    [DataRow("https://a.test/mo/q/checkurl", true)]
    [DataRow("https://a.test/mo/q/checkurl?url=", true)]
    public void DirectLinksAndRedirectsWithoutTargetKeepTheOriginalUri(string raw, bool external)
    {
        var link = new FragLink { RawUrl = new Uri(raw) };
        Assert.AreEqual(external, link.IsExternal);
        Assert.AreSame(link.RawUrl, link.Url);
    }

    [TestMethod]
    public void MalformedRedirectFailsOnlyWhenItsDestinationIsRead()
    {
        var link = new FragLink { RawUrl = new Uri("https://a.test/mo/q/checkurl?url=relative") };

        Assert.AreSame(link.RawUrl, link.ToDict()["link"]);
        Assert.ThrowsExactly<UriFormatException>(() => _ = link.Url);
    }

    [TestMethod]
    public void LinksAndPromotionsHaveSeparateDisplayAndExportRules()
    {
        var post = new Post
        {
            Content =
            {
                new PbContent { Type = 1, Link = "https://a.test/", Text = "标题" },
                new PbContent { Type = 35, TiebaplusInfo = new() { Desc = "推荐", JumpUrl = "https://b.test/" } }
            }
        };

        var content = PostMapper.FromTbData(Post.Parser.ParseFrom(post.ToByteArray())).Content;

        Assert.IsEmpty(content.TiebaPluses.Single().ToDict());
        const string link = "FragLink Text: https://a.test/, Title: 标题, RawUrl: https://a.test/, Url: https://a.test/, IsExternal: False";
        const string plus = "FragTiebaPlus Text: 推荐, Url: https://b.test/";
        Assert.AreEqual($"Text: https://a.test/推荐, Links: [{link}], TiebaPluses: [{plus}], Frags: [{link}, {plus}]",
            content.ToString());
    }

    [TestMethod]
    public void InlineVideoKeepsDurationWhileVoiceExportsWholeSecondsAsMilliseconds()
    {
        var post = new Post
        {
            Content =
            {
                new PbContent { Type = 5, Link = "movie", Src = "cover", DuringTime = 3234, Width = 80, Height = 45, Count = 7 },
                new PbContent { Type = 10, VoiceMd5 = "audio", DuringTime = 2999 }
            }
        };

        var content = PostMapper.FromTbData(Post.Parser.ParseFrom(post.ToByteArray())).Content;

        Assert.IsNotNull(content.Video);
        Assert.IsNotNull(content.Voice);
        Assert.IsTrue(content.Video.IsValid());
        Assert.IsTrue(content.Voice.IsValid());
        Assert.AreEqual(3234u, content.Video.Duration);
        Assert.AreEqual(2, content.Voice.Duration);
        AssertExport(content.Video, ("type", "5"), ("link", "movie"), ("src", "cover"));
        AssertExport(content.Voice, ("type", "10"), ("voice_md5", "audio"), ("during_time", 2000));
        const string video = "FragVideo Src: movie, CoverSrc: cover, Duration: 3234, Width: 80, Height: 45, ViewNum: 7";
        const string voice = "FragVoice Md5: audio, Duration: 2";
        Assert.AreEqual($"Text: , Video: {video}, Voice: {voice}, Frags: [{video}, {voice}]", content.ToString());
    }

    [TestMethod]
    [DataRow("2999", 2, 2000)]
    [DataRow("2999e0", 0, 0)]
    [DataRow("", 0, 0)]
    public void SummaryVoiceMapperAcceptsIntegralMillisecondsOnly(string duration, int seconds, int milliseconds)
    {
        // 这个独立重载与历史摘要的 ContentMapper 浮点解析规则不同。
        var input = new Summary { Type = 10, VoiceMd5 = "note", DuringTime = duration };

        var voice = FragVoiceMapper.FromTbData(Summary.Parser.ParseFrom(input.ToByteArray()));

        Assert.IsTrue(voice.IsValid());
        Assert.AreEqual(seconds, voice.Duration);
        Assert.AreEqual(milliseconds, voice.ToDict()["during_time"]);
    }

    private static void AssertExport(IFrag fragment, params (string Key, object Value)[] expected)
    {
        var export = fragment.ToDict();
        Assert.HasCount(expected.Length, export);
        foreach (var (key, value) in expected)
            Assert.AreEqual(value, export[key], key);
    }
}
