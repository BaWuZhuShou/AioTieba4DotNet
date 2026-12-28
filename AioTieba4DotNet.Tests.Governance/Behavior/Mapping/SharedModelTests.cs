#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Models.Threads;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class SharedModelTests
{
    [TestMethod]
    public void EmptyPollHasNoVoteAndValidOptionsKeepOrder()
    {
        Assert.IsNull(VoteInfoMapper.FromTbData(null));
        Assert.IsNull(VoteInfoMapper.FromTbData(new PollInfo()));
        Assert.IsNull(VoteInfoMapper.FromTbData(new PollInfo { Title = "", TotalPoll = 2 }));

        var thread = new ThreadInfo
        {
            PollInfo = new PollInfo
            {
                Title = "选择", IsMulti = 1, TotalPoll = 7, TotalNum = 5,
                Options =
                {
                    new PollInfo.Types.PollOption { Text = "甲", Num = 3 },
                    new PollInfo.Types.PollOption { Text = "乙", Num = 4 }
                }
            }
        };
        var vote = ThreadMapper.FromTbData(ThreadInfo.Parser.ParseFrom(thread.ToByteArray())).VoteInfo;

        Assert.IsNotNull(vote);
        Assert.AreEqual("选择", vote.Title);
        Assert.IsTrue(vote.IsMulti);
        var optionTexts = vote.Options.Select(option => option.Text).ToArray();
        string[] expectedTexts = ["甲", "乙"];
        long[] expectedVotes = [3, 4];
        CollectionAssert.AreEqual(expectedTexts, optionTexts);
        CollectionAssert.AreEqual(expectedVotes, vote.Options.Select(option => option.VoteNum).ToArray());
        Assert.AreEqual(7L, vote.TotalVotes);
        Assert.AreEqual(5L, vote.TotalUsers);
        Assert.AreEqual("Title: 选择, IsMulti: True, Options: 甲, 乙, TotalVotes: 7, TotalUsers: 5", vote.ToString());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void OnlyFlagOneEnablesMultipleChoicesEvenWhenOptionsAreEmpty(int flag)
    {
        var vote = VoteInfoMapper.FromTbData(new PollInfo { Title = " ", IsMulti = flag });

        Assert.IsNotNull(vote);
        Assert.IsFalse(vote.IsMulti);
        Assert.IsEmpty(vote.Options);
        Assert.AreEqual("Title:  , IsMulti: False, Options: , TotalVotes: 0, TotalUsers: 0", vote.ToString());
    }

    [TestMethod]
    public void NullEnumerableStartsEmptyButNullListIsRejected()
    {
        var items = new AppendableNames(null);
        Assert.IsFalse(items.Any());
        Assert.IsEmpty(items.Objs);
        items.Append("甲");
        Assert.IsTrue(items.Any());
        Assert.AreEqual("甲", items[0]);

        Assert.ThrowsExactly<ArgumentNullException>(() => new Containers<string>((List<string>)null!));
    }

    [TestMethod]
    public void BothEnumeratorsPreserveOrderAndDuplicatesAfterAppend()
    {
        string[] source = ["甲", "乙"];
        var names = new AppendableNames(source);
        source[0] = "丙";
        names.Append("甲");

        string[] expected = ["甲", "乙", "甲"];
        Assert.HasCount(3, names);
        CollectionAssert.AreEqual(expected, names.ToArray());
        var untyped = new List<object>();
        foreach (var name in (IEnumerable)names)
            untyped.Add(name);
        CollectionAssert.AreEqual(expected, untyped);
    }

    [TestMethod]
    public void ListSnapshotSurvivesRejectedEdits()
    {
        var source = new List<int> { 3, 8 };
        var numbers = new Containers<int>(source);
        source.Clear();

        int[] expected = [3, 8];
        Assert.ThrowsExactly<NotImplementedException>(() => numbers.SetItem(1, 9));
        CollectionAssert.AreEqual(expected, numbers.Objs.ToArray());
        Assert.ThrowsExactly<NotImplementedException>(() => numbers.RemoveAt(0));
        CollectionAssert.AreEqual(expected, numbers.ToArray());
    }

    [TestMethod]
    [DataRow("新", "旧", "账号", "头像", "新", "新", "账号", "账号")]
    [DataRow("", "旧", "账号", "头像", "旧", "旧", "账号", "账号")]
    [DataRow("", "", "账号", "", "", "账号", "账号", "账号")]
    [DataRow("新", "旧", "", "头像", "新", "新", "新/头像", "头像")]
    [DataRow("", "旧", "", "头像", "旧", "旧", "旧/头像", "头像")]
    [DataRow("", "", "", "头像", "", "", "/头像", "头像")]
    [DataRow("", "", "", "", "", "", "71", "71")]
    public void UserNamesDependOnDisplayLogOrTextContext(string current, string legacy, string name,
        string portrait, string nickname, string display, string log, string text)
    {
        var user = new UserInfo
        {
            UserId = 71, NickNameNew = current, NickNameOld = legacy, UserName = name, Portrait = portrait
        };

        Assert.AreEqual(nickname, user.NickName);
        Assert.AreEqual(display, user.ShowName);
        Assert.AreEqual(log, user.LogName);
        Assert.AreEqual(text, user.ToString());
    }

    [TestMethod]
    public void DefaultEqualityRequiresTheSameRuntimeTypeAndId()
    {
        var user = new UserInfo { UserId = 42, UserName = "旧" };
        var renamed = new UserInfo { UserId = 42, UserName = "新" };
        var author = new UserInfoT { UserId = 42 };

        Assert.IsFalse(user.Equals(null));
        Assert.AreEqual(user, renamed);
        Assert.AreEqual(42, user.GetHashCode());
        Assert.AreEqual(user.GetHashCode(), renamed.GetHashCode());
        Assert.AreNotEqual(user, new UserInfo { UserId = 43 });
        Assert.AreNotEqual(user, author);
        Assert.AreNotEqual(author, user);
        var users = new HashSet<UserInfo> { user, renamed, author };
        Assert.HasCount(2, users);
        Assert.IsTrue(users.TryGetValue(renamed, out var storedUser));
        Assert.AreSame(user, storedUser);
        Assert.IsTrue(user.Equals(storedUser));
    }

    [TestMethod]
    public void UserIdComparerDeduplicatesAcrossTypesAndHandlesMissingUsers()
    {
        var user = new UserInfo { UserId = 42 };
        var author = new UserInfoT { UserId = 42 };
        var other = new UserInfo { UserId = 43 };
        var comparer = UserInfo.UserIdComparer;

        Assert.IsTrue(comparer.Equals(null, null));
        Assert.IsTrue(comparer.Equals(user, user));
        Assert.IsFalse(comparer.Equals(null, user));
        Assert.IsFalse(comparer.Equals(user, null));
        Assert.IsTrue(comparer.Equals(user, author));
        Assert.IsFalse(comparer.Equals(user, other));
        Assert.AreEqual(42, comparer.GetHashCode(author));
        Assert.HasCount(2, new HashSet<UserInfo>(comparer) { user, author, other });
    }

    private sealed class AppendableNames(IEnumerable<string>? names) : Containers<string>(names)
    {
        internal void Append(string name) => Add(name);
    }
}
