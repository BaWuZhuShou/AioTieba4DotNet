#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Admins;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class AdminLogModelTests
{
    [TestMethod]
    public void IncompleteLogRowIsHandled()
    {
        const string postRow = """
            <tr><td><div class="post_meta"><a href="/home?id=tb.1">甲</a><time>04-24 09:50</time></div>
                <h1><a href="/p/42">标题</a></h1><div>正文</div></td><td>删帖</td><td>乙</td></tr>
            """;
        const string userRow = "<tr><td>用户</td><td>封禁</td><td>3 天</td><td>乙</td></tr>";
        var emptyList = BawuPostLogsMapper.FromTbData(postRow);

        Assert.AreEqual(0, emptyList.Count);
        Assert.IsEmpty(BawuUserLogsMapper.FromTbData(userRow));
    }

    [TestMethod]
    public void PostRowsRequireBothMetadataAndContent()
    {
        var logs = BawuPostLogsMapper.FromTbData("""
            <table>
              <tr><td><h1><a href="/p/1">标题</a></h1><div>正文</div></td>
                  <td>删帖</td><td>甲</td><td>2024-06-01 12:01</td></tr>
              <tr><td><div class="post_meta"><a href="/home?id=tb.1">乙</a><time>06-01 12:00</time></div></td>
                  <td>删帖</td><td>甲</td><td>2024-06-01 12:01</td></tr>
            </table>
            """);

        Assert.IsEmpty(logs);
    }

    [TestMethod]
    public void ReplyPreservesMediaOrderDecodedLinksAndUnspecifiedLocalTimes()
    {
        var logs = BawuPostLogsMapper.FromTbData("""
            <table><tr><td>
              <a href="/origin/a?x=1&amp;y=2"><img original="/thumb/abc.JPG?a=1&amp;b=2"></a>
              <a href="/origin/b"><img original="/thumb/b.png"></a>
              <div class="post_meta"><a href="/home?id=tb.1#/detail">甲</a><time>12月31日  23:59</time></div>
              <h1><a href="/p/810?pn=2#910">回复：山&amp;海</a></h1>
              <div>123456789012<b>甲</b>&nbsp;   &lt;乙&gt;</div>
            </td><td>删<b>帖</b></td><td> 管理 &amp; 员 </td><td>2024-01-0100:05</td></tr></table>
            <div class="tbui_pagination"><li class="active"><a>1</a></li>(4)</div>
            """);

        var reply = logs.Single();
        Assert.AreEqual((810L, 910L, "山&海", "甲 <乙>"), (reply.Tid, reply.Pid, reply.Title, reply.Text));
        Assert.AreEqual(("tb.1", "删帖", "管理 & 员"), (reply.PostPortrait, reply.OperationType, reply.OperatorUserName));
        Assert.AreEqual(new DateTime(1904, 12, 31, 23, 59, 0, DateTimeKind.Unspecified), reply.PostTime);
        Assert.AreEqual(new DateTime(2024, 1, 1, 0, 5, 0, DateTimeKind.Unspecified), reply.OperationTime);
        Assert.AreEqual(DateTimeKind.Unspecified, reply.PostTime.Kind);
        Assert.AreEqual(DateTimeKind.Unspecified, reply.OperationTime.Kind);
        Assert.HasCount(2, reply.Medias);
        var first = reply.Medias[0];
        var second = reply.Medias[1];
        Assert.AreEqual(("/thumb/abc.JPG?a=1&b=2", "/origin/a?x=1&y=2", "abc"),
            (first.Src, first.OriginSrc, first.Hash));
        Assert.AreEqual(("/thumb/b.png", "/origin/b", ""), (second.Src, second.OriginSrc, second.Hash));
        Assert.AreEqual((1, 4, true, false),
            (logs.Page.CurrentPage, logs.Page.TotalPage, logs.HasMore, logs.Page.HasPrevious));
    }

    [TestMethod]
    [DataRow("/p/31#31", "回复：标题", "短文", 31L, 0L, "回复：标题", "回复：标题\n短文")]
    [DataRow("/p/31#32", "主题", "", 31L, 0L, "主题", "主题")]
    [DataRow("/p/31#32", "回复：标题", "123456789012", 31L, 32L, "标题", "123456789012")]
    [DataRow("/p/31#bad", "回复：标题", "内容", 31L, 0L, "标题", "内容")]
    [DataRow("/p/bad#32", "回复：标题", "内容", 0L, 32L, "标题", "内容")]
    [DataRow("/unknown", "主题", "内容", 0L, 0L, "主题", "主题\n内容")]
    public void ThreadAndReplyFormattingUsesBothIdsAndTitlePrefix(string href, string title, string body,
        long tid, long pid, string expectedTitle, string expectedText)
    {
        var post = BawuPostLogsMapper.FromTbData(PostRow(href, title, body, "04-24 09:50")).Single();

        Assert.AreEqual((tid, pid, expectedTitle, expectedText), (post.Tid, post.Pid, post.Title, post.Text));
        Assert.AreEqual(new DateTime(1904, 4, 24, 9, 50, 0, DateTimeKind.Unspecified), post.PostTime);
        Assert.IsEmpty(post.Medias);
    }

    [TestMethod]
    public void InvalidYearlessDateFailsInsteadOfDroppingThePost()
    {
        var html = PostRow("/p/42", "标题", "内容", "04-31 09:50");

        var error = Assert.ThrowsExactly<FormatException>(() => BawuPostLogsMapper.FromTbData(html));

        Assert.Contains("04-31 09:50", error.Message);
    }

    [TestMethod]
    [DataRow("1 2 天", 12)]
    [DataRow("三天", 0)]
    [DataRow("3", 0)]
    public void UserLogReadsDayUnitsAndUsesLastTwoCellsForOperatorAndTime(string duration, int expected)
    {
        var logs = BawuUserLogsMapper.FromTbData($"""
            <tr><td><a href="/home?id=tb.2&amp;page=2">用户</a></td><td>封禁</td>
                <td>{duration}</td><td>备注</td><td>甲&amp;乙</td><td>2024-03-14 09:26</td></tr>
            <div class="breadcrumbs"><em>31</em></div>
            <div class="tbui_pagination"><li class="active">2</li>(4)</div>
            """);

        var entry = logs.Single();
        Assert.AreEqual(("tb.2", "封禁", expected, "甲&乙"),
            (entry.UserPortrait, entry.OperationType, entry.OperationDurationDays, entry.OperatorUserName));
        Assert.AreEqual(new DateTime(2024, 3, 14, 9, 26, 0, DateTimeKind.Unspecified), entry.OperationTime);
        Assert.AreEqual(DateTimeKind.Unspecified, entry.OperationTime.Kind);
        Assert.AreEqual((2, 4, 31, true, true),
            (logs.Page.CurrentPage, logs.Page.TotalPage, logs.Page.TotalCount, logs.HasMore, logs.Page.HasPrevious));
    }

    [TestMethod]
    [DataRow(0, "(6)", 0, false)]
    [DataRow(8, "(6)", 1, false)]
    [DataRow(21, "<li class='active'>3</li>", 3, true)]
    public void IncompletePaginationInfersASinglePageOrUsesTheActivePage(int count, string pagination,
        int page, bool previous)
    {
        var logs = BawuUserLogsMapper.FromTbData($"""
            <div class="breadcrumbs"><em>{count}</em></div>
            <div class="tbui_pagination">{pagination}</div>
            """);

        Assert.AreEqual((page, page, count, false, previous),
            (logs.Page.CurrentPage, logs.Page.TotalPage, logs.Page.TotalCount, logs.HasMore, logs.Page.HasPrevious));
    }

    [TestMethod]
    public void LogCollectionsRequirePageMetadata()
    {
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new BawuPostLogs([], null!)).ParamName);
        Assert.AreEqual("page", Assert.ThrowsExactly<ArgumentNullException>(() => new BawuUserLogs([], null!)).ParamName);
    }

    private static string PostRow(string href, string title, string body, string time) => $"""
        <tr><td><div class="post_meta"><a href="/home?id=post">甲</a><time>{time}</time></div>
            <h1><a href="{href}">{title}</a></h1><div>{body}</div></td>
            <td>删帖</td><td>乙</td><td>2024-05-01 10:00</td></tr>
        """;
}
