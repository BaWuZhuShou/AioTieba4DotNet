#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models.Messages;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Transport;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GroupMsg = GetGroupMsgResIdl.Types.DataRes.Types.GroupMsg;
using InitialGroup = UpdateClientInfoResIdl.Types.DataRes.Types.GroupInfo;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Messages;

[TestClass]
public sealed class PrivateMessageFlowTests
{
    [TestMethod]
    public async Task CanceledOperationsReturnCanceledTasksBeforeValidatingArguments()
    {
        using var client = new MessageClient();
        var token = new CancellationToken(canceled: true);

        Task[] operations =
        [
            client.Messages.GetGroupMessagesAsync(0, token),
            client.Messages.GetGroupMessagesAsync(null!, 0, token),
            client.Messages.SendMessageAsync(0, "", token),
            client.Messages.SetMessageReadAsync(null!, token)
        ];
        foreach (var operation in operations)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => operation);
            Assert.AreEqual(token, error.CancellationToken);
            Assert.IsTrue(operation.IsCanceled);
        }
        client.AssertComplete();
    }

    [TestMethod]
    public async Task InvalidGroupIdsFailBeforeGetTypeAndInitialization()
    {
        using var client = new MessageClient();
        var messages = client.Messages;

        await AssertArgumentAsync<ArgumentNullException>(messages.GetGroupMessagesAsync(null!, 0), "groupIds");
        await AssertArgumentAsync<ArgumentException>(messages.GetGroupMessagesAsync([], 0), "groupIds");
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.GetGroupMessagesAsync([7, 0], 0), "groupIds");
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.GetGroupMessagesAsync([7], 0), "getType");
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.GetGroupMessagesAsync(0), "getType");
        client.AssertComplete();
    }

    [TestMethod]
    public async Task InvalidSendFailsBeforeInitialization()
    {
        using var client = new MessageClient();

        await AssertArgumentAsync<ArgumentOutOfRangeException>(client.Messages.SendMessageAsync(0, ""), "userId");
        await AssertArgumentAsync<ArgumentException>(client.Messages.SendMessageAsync(42, " "), "content");
        client.AssertComplete();
    }

    [TestMethod]
    public async Task InvalidReceiptFailsBeforeInitialization()
    {
        using var client = new MessageClient();
        var messages = client.Messages;

        await AssertArgumentAsync<ArgumentNullException>(messages.SetMessageReadAsync(null!), "message");
        var nonPrivate = messages.SetMessageReadAsync(new WsMessage
        {
            GroupType = (int)GroupType.Chatroom, User = new UserInfo()
        });
        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => nonPrivate);
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.SetMessageReadAsync(Receipt(0, 0)), "userId");
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.SetMessageReadAsync(Receipt(42, 0)), "messageId");
        client.AssertComplete();
    }

    [TestMethod]
    public async Task NoPositiveGroupIdsSkipsOnlyImplicitReads()
    {
        using var client = new MessageClient();
        client.ExpectInit(new InitialGroup { GroupId = 0, GroupType = 6, LastMsgId = 10 });

        Assert.IsEmpty(await client.Messages.GetGroupMessagesAsync());

        client.Socket.Expect(202003, bytes => ReadGroups(bytes, "2", (7, 0)));
        Assert.IsEmpty(await client.Messages.GetGroupMessagesAsync([7], 2));
        client.AssertComplete();
    }

    [TestMethod]
    public async Task MissingPrivateGroupRejectsReceiptBeforeWarmupAndSendAfterWarmup()
    {
        using var client = new MessageClient();
        client.ExpectInit(new InitialGroup { GroupId = 9, GroupType = 1, LastMsgId = 10 });
        client.Socket.Expect(202003, bytes => ReadGroups(bytes, "1", (9, 10)));

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => client.Messages.SetMessageReadAsync(Receipt()));
        Assert.AreEqual(1, client.Socket.ConnectionCount);
        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => client.Messages.SendMessageAsync(42, "msg"));
        Assert.AreEqual(2, client.Socket.ConnectionCount);

        Assert.IsEmpty(await client.Messages.GetGroupMessagesAsync());
        client.AssertComplete();
    }

    [TestMethod]
    public async Task FailedAndZeroIdSendsDoNotAdvanceThePreviousCursor()
    {
        using var client = new MessageClient();
        client.ExpectInit(new InitialGroup { GroupId = 7, GroupType = 6, LastMsgId = 10 });
        client.ExpectSend(1001, 12);
        client.Socket.Expect(205001, _ => new CommitPersonalMsgResIdl
        {
            Error = new Error(),
            Data = new CommitPersonalMsgResIdl.Types.DataRes
            {
                MsgId = 99,
                BlockInfo = new CommitPersonalMsgResIdl.Types.DataRes.Types.BlockInfo { BlockErrno = 42 }
            }
        });
        client.ExpectSend(1001, 0);
        client.ExpectSend(1001, 14);
        client.Socket.Expect(202003, bytes => ReadGroups(bytes, "1", (7, 12)));

        Assert.AreEqual(12L, await client.Messages.SendMessageAsync(42, "msg"));
        var failure = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => client.Messages.SendMessageAsync(42, "msg"));
        Assert.AreEqual(42, failure.Code);
        Assert.AreEqual(0L, await client.Messages.SendMessageAsync(42, "msg"));
        Assert.AreEqual(14L, await client.Messages.SendMessageAsync(42, "msg"));
        Assert.IsEmpty(await client.Messages.GetGroupMessagesAsync());
        client.AssertComplete();
    }

    [TestMethod]
    [DataRow(205001)]
    [DataRow(202003)]
    public async Task InFlightCancellationKeepsBothCursorValues(int command)
    {
        using var client = new MessageClient();
        using var cancellation = new CancellationTokenSource();
        client.ExpectInit(new InitialGroup { GroupId = 7, GroupType = 6, LastMsgId = 10 });
        client.ExpectSend(1001, 12);
        Assert.AreEqual(12L, await client.Messages.SendMessageAsync(42, "msg"));

        var sent = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ExpectSendOrRead(client, command, token =>
        {
            sent.SetResult(token);
            return reply.Task.WaitAsync(token);
        });
        Task pending = command == 205001
            ? client.Messages.SendMessageAsync(42, "msg", cancellation.Token)
            : client.Messages.GetGroupMessagesAsync(cancellationToken: cancellation.Token);

        var timeout = TimeSpan.FromSeconds(10);
        try
        {
            Assert.AreEqual(cancellation.Token, await sent.Task.WaitAsync(timeout));
            Assert.IsFalse(pending.IsCompleted);
            await cancellation.CancelAsync();
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => pending.WaitAsync(timeout));
            Assert.AreEqual(cancellation.Token, error.CancellationToken);
            Assert.IsTrue(pending.IsCanceled);
        }
        finally
        {
            reply.TrySetResult();
        }

        client.ExpectSend(1001, 14);
        client.Socket.Expect(202003, bytes => ReadGroups(bytes, "1", (7, 12)));
        Assert.AreEqual(14L, await client.Messages.SendMessageAsync(42, "msg"));
        Assert.IsEmpty(await client.Messages.GetGroupMessagesAsync());
        Assert.AreEqual(5, client.Socket.ConnectionCount);
        client.AssertComplete();
    }

    [TestMethod]
    [DataRow(205001)]
    [DataRow(202003)]
    public async Task SuccessfulReplyAdvancesCursorDespiteLateCancellation(int command)
    {
        using var client = new MessageClient();
        using var cancellation = new CancellationTokenSource();
        client.ExpectInit(new InitialGroup { GroupId = 7, GroupType = 6, LastMsgId = 10 });
        client.ExpectSend(1001, 12);
        Assert.AreEqual(12L, await client.Messages.SendMessageAsync(42, "msg"));

        // 传输已取得成功回执，在交给调用方前取消令牌。
        ExpectSendOrRead(client, command, _ => cancellation.CancelAsync());
        var result = command == 205001
            ? await client.Messages.SendMessageAsync(42, "msg", cancellation.Token)
            : (await client.Messages.GetGroupMessagesAsync(cancellationToken: cancellation.Token))[0].Messages[0].MsgId;
        Assert.IsTrue(cancellation.IsCancellationRequested);
        Assert.AreEqual(13L, result);

        client.ExpectSend(1201, 14);
        client.Socket.Expect(202003, bytes => ReadGroups(bytes, "1", (7, 13)));
        Assert.AreEqual(14L, await client.Messages.SendMessageAsync(42, "msg"));
        Assert.IsEmpty(await client.Messages.GetGroupMessagesAsync());
        Assert.AreEqual(5, client.Socket.ConnectionCount);
        client.AssertComplete();
    }

    [TestMethod]
    public async Task ReceiptUsesBootstrapGroupWithoutAdvancingEitherClient()
    {
        using var first = new MessageClient();
        using var second = new MessageClient();
        first.ExpectInit(new InitialGroup { GroupId = 7, GroupType = 6, LastMsgId = 10 });
        second.ExpectInit(new InitialGroup { GroupId = 7, GroupType = 6, LastMsgId = 30 });
        first.ExpectSend(1001, 12);
        first.Socket.Expect(205006, bytes =>
        {
            var data = CommitReceivedPmsgReqIdl.Parser.ParseFrom(bytes).Data;
            Assert.AreEqual(7L, data.GroupId);
            Assert.AreEqual(42L, data.ToUid);
            Assert.AreEqual(87L, data.MsgId);
            return new CommitReceivedPmsgResIdl { Error = new Error() };
        });
        second.Socket.Expect(202003, bytes => ReadGroups(bytes, "1", (7, 30)));
        first.ExpectSend(1001, 14);
        first.Socket.Expect(202003, bytes => ReadGroups(bytes, "1", (7, 12)));

        Assert.AreEqual(12L, await first.Messages.SendMessageAsync(42, "msg"));
        Assert.IsTrue(await first.Messages.SetMessageReadAsync(Receipt()));
        Assert.IsEmpty(await second.Messages.GetGroupMessagesAsync());
        Assert.AreEqual(14L, await first.Messages.SendMessageAsync("name", "msg"));
        Assert.IsEmpty(await first.Messages.GetGroupMessagesAsync());
        first.AssertComplete();
        second.AssertComplete();
    }

    [TestMethod]
    public async Task ReadsPreserveGroupOrderAndDuplicatesAndAdvanceByMaximumMessageId()
    {
        using var client = new MessageClient();
        client.ExpectInit(
            new InitialGroup { GroupId = 9, GroupType = 2, LastMsgId = 20 },
            new InitialGroup { GroupId = 7, GroupType = 6, LastMsgId = 10 });
        client.Socket.Expect(202003, bytes =>
        {
            var response = ReadGroups(bytes, "2", (7, 10), (5, 0), (7, 10));
            response.Data.GroupInfo.Add(Group(7, 16, 12));
            response.Data.GroupInfo.Add(Group(5, 22, 18));
            return response;
        });
        client.Socket.Expect(202003, bytes =>
        {
            var response = ReadGroups(bytes, "1", (9, 20), (7, 10), (5, 22));
            response.Data.GroupInfo.Add(Group(7));
            return response;
        });
        client.ExpectSend(1001, 19);
        client.Socket.Expect(202003, bytes => ReadGroups(bytes, "1", (7, 16)));

        var groups = await client.Messages.GetGroupMessagesAsync([7, 5, 7], 2);
        Assert.AreEqual(2, groups.Count);
        Assert.AreEqual(16L, groups[0].Messages[0].MsgId);
        Assert.AreEqual(5L, groups[1].GroupId);
        var empty = await client.Messages.GetGroupMessagesAsync();
        Assert.IsEmpty(empty[0].Messages);
        Assert.AreEqual(19L, await client.Messages.SendMessageAsync(42, "msg"));
        Assert.IsEmpty(await client.Messages.GetGroupMessagesAsync([7]));
        client.AssertComplete();
    }

    private static void ExpectSendOrRead(MessageClient client, int command, Func<CancellationToken, Task> beforeReply)
    {
        if (command == 205001)
        {
            client.ExpectSend(1001, 13, beforeReply);
            return;
        }

        client.Socket.Expect(command, bytes =>
        {
            var response = ReadGroups(bytes, "1", (7, 10));
            response.Data.GroupInfo.Add(Group(7, 13));
            return response;
        }, beforeReply);
    }

    private static async Task AssertArgumentAsync<T>(Task task, string parameter) where T : ArgumentException
    {
        var error = await Assert.ThrowsExactlyAsync<T>(() => task);
        Assert.AreEqual(parameter, error.ParamName);
    }

    private static WsMessage Receipt(long userId = 42, long messageId = 87) => new()
    {
        GroupType = (int)GroupType.PrivateMessage, GroupId = 99, MsgId = messageId, User = new UserInfo { UserId = userId }
    };

    private static GetGroupMsgResIdl ReadGroups(byte[] bytes, string getType, params (long, long)[] expected)
    {
        var data = GetGroupMsgReqIdl.Parser.ParseFrom(bytes).Data;
        Assert.AreEqual(getType, data.Gettype);
        CollectionAssert.AreEqual(expected, data.GroupMids.Select(group => (group.GroupId, group.LastMsgId)).ToArray());
        return new GetGroupMsgResIdl { Error = new Error(), Data = new GetGroupMsgResIdl.Types.DataRes() };
    }

    private static GroupMsg Group(long groupId, params long[] ids)
    {
        var group = new GroupMsg { GroupInfo = new GroupMsg.Types.GroupInfo { GroupId = groupId, GroupType = 1 } };
        foreach (var id in ids)
            group.MsgList.Add(new GroupMsg.Types.MsgInfo
            {
                MsgId = id, UserInfo = new GroupMsg.Types.MsgInfo.Types.UserInfo { UserId = 42 }
            });
        return group;
    }

    private sealed class MessageClient : IDisposable
    {
        private readonly ForumLookupTestTransport _transport = new();
        private readonly TiebaClientSession _session;
        internal QueuedWebSocket Socket { get; } = new();
        internal MessagesModule Messages { get; }

        internal MessageClient()
        {
            _session = Socket.CreateSession(_transport);
            Messages = new MessagesModule(
                new MessagesProtocol(new TiebaOperationDispatcher(_session), new RecordingMessageUsers(42)));
        }

        internal void ExpectInit(params InitialGroup[] groups) => Socket.Expect(1001, _ => new UpdateClientInfoResIdl
        {
            Error = new Error(),
            Data = new UpdateClientInfoResIdl.Types.DataRes { GroupInfo = { groups } }
        });

        internal void ExpectSend(long recordId, long messageId, Func<CancellationToken, Task>? beforeReply = null)
            => Socket.Expect(205001, bytes =>
            {
                var data = CommitPersonalMsgReqIdl.Parser.ParseFrom(bytes).Data;
                Assert.AreEqual(recordId, data.RecordId);
                Assert.AreEqual(42L, data.ToUid);
                Assert.AreEqual("msg", data.Content);
                return new CommitPersonalMsgResIdl
                {
                    Error = new Error(),
                    Data = new CommitPersonalMsgResIdl.Types.DataRes { MsgId = messageId }
                };
            }, beforeReply);

        internal void AssertComplete()
        {
            Socket.AssertComplete();
            _transport.AssertComplete();
        }

        public void Dispose()
        {
            _session.Dispose();
            _transport.Dispose();
        }
    }
}
