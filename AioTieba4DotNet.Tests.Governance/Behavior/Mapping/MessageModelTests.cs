#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Api.PushNotify;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Messages;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GroupMsg = GetGroupMsgResIdl.Types.DataRes.Types.GroupMsg;
using PusherMsg = PushNotifyResIdl.Types.PusherMsg;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class MessageModelTests
{
    [TestMethod]
    public void UnknownMessageKeepsRawType()
    {
        var input = new GroupMsg
        {
            GroupInfo = new() { GroupId = 5000000001, GroupType = 73 },
            MsgList = { new GroupMsg.Types.MsgInfo { MsgId = 6000000002, MsgType = 99999, Content = "新类型" } }
        };

        var group = WsMsgGroupMapper.FromTbData(GroupMsg.Parser.ParseFrom(input.ToByteArray()));
        var message = group.Messages.Single();

        Assert.AreEqual(73, group.GroupType);
        Assert.AreEqual(GroupType.Unknown, group.GroupTypeValue);
        Assert.AreEqual(5000000001L, group.GroupId);
        Assert.AreEqual(5000000001L, message.GroupId);
        Assert.AreEqual(73, message.GroupType);
        Assert.AreEqual(GroupType.Unknown, message.GroupTypeValue);
        Assert.AreEqual(6000000002L, message.MsgId);
        Assert.AreEqual(99999, message.MsgType);
        Assert.AreEqual(MsgType.Unknown, message.MsgTypeValue);
        Assert.AreEqual("新类型", message.Text);
    }

    [TestMethod]
    [DataRow(1, 2, GroupType.PrivateMessage, MsgType.System)]
    [DataRow(2, 1, GroupType.Chatroom, MsgType.Text)]
    [DataRow(0, 0, GroupType.Unknown, MsgType.Unknown)]
    [DataRow(-1, 1, GroupType.Unknown, MsgType.Text)]
    [DataRow(2, -1, GroupType.Chatroom, MsgType.Unknown)]
    public void GroupAndMessageTypesAreDecodedIndependently(int groupType, int messageType,
        GroupType expectedGroup, MsgType expectedMessage)
    {
        var input = new GroupMsg
        {
            GroupInfo = new() { GroupType = groupType },
            MsgList = { new GroupMsg.Types.MsgInfo { MsgType = messageType } }
        };

        var group = WsMsgGroupMapper.FromTbData(GroupMsg.Parser.ParseFrom(input.ToByteArray()));
        var message = group.Messages.Single();

        Assert.AreEqual(expectedGroup, group.GroupTypeValue);
        Assert.AreEqual(expectedGroup, message.GroupTypeValue);
        Assert.AreEqual(expectedMessage, message.MsgTypeValue);
        Assert.AreEqual(groupType, group.GroupType);
        Assert.AreEqual(groupType, message.GroupType);
        Assert.AreEqual(messageType, message.MsgType);
    }

    [TestMethod]
    public void NotificationsKeepOrderAndIdentifiersWhenTimeIsMalformed()
    {
        var input = new PushNotifyResIdl
        {
            MultiMsg =
            {
                new PusherMsg { Data = new() { Et = "5000000001" } },
                new PusherMsg { Data = new() { Et = "bad", Type = 9, GroupId = 21, GroupType = 73, MsgId = 42 } },
                new PusherMsg { Data = new() }
            }
        };

        var notifications = PushNotify.ParseBody(input.ToByteArray());

        Assert.HasCount(3, notifications);
        Assert.AreEqual(5000000001L, notifications[0].CreateTime);
        var malformedTime = notifications[1];
        Assert.AreEqual(0L, malformedTime.CreateTime);
        Assert.AreEqual(9, malformedTime.NoteType);
        Assert.AreEqual(21L, malformedTime.GroupId);
        Assert.AreEqual(73, malformedTime.GroupType);
        Assert.AreEqual(42L, malformedTime.MsgId);
        Assert.AreEqual(0L, notifications[2].CreateTime);
    }

    [TestMethod]
    public void MissingGroupOrNotificationDataStillFailsDuringMapping()
    {
        var group = GroupMsg.Parser.ParseFrom(new GroupMsg().ToByteArray());
        var notification = PusherMsg.Parser.ParseFrom(new PusherMsg().ToByteArray());

        Assert.ThrowsExactly<NullReferenceException>(() => WsMsgGroupMapper.FromTbData(group));
        Assert.ThrowsExactly<NullReferenceException>(() => WsNotifyMapper.FromTbData(notification));
    }
}
