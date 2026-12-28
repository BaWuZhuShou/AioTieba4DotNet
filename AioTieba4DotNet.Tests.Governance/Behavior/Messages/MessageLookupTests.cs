#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Transport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Messages;

[TestClass]
public sealed class MessageLookupTests
{
    private static readonly string[] ExpectedPanelCalls = ["panel:name"];

    [TestMethod]
    public async Task LookupFailureDoesNotStartSend()
    {
        using var transport = new ForumLookupTestTransport();
        using var session = new QueuedWebSocket().CreateSession(transport);
        var users = new RecordingMessageUsers(0);
        var messages = new MessagesProtocol(new TiebaOperationDispatcher(session), users);

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => messages.SendMessageAsync("name", "msg"));

        CollectionAssert.AreEqual(ExpectedPanelCalls, users.Calls);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task PreCanceledSendSkipsLookup()
    {
        using var transport = new ForumLookupTestTransport();
        using var session = new QueuedWebSocket().CreateSession(transport);
        var users = new RecordingMessageUsers(42);
        var messages = new MessagesProtocol(new TiebaOperationDispatcher(session), users);
        var token = new CancellationToken(canceled: true);

        var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => messages.SendMessageAsync("name", "msg", token));

        Assert.AreEqual(token, error.CancellationToken);
        Assert.IsEmpty(users.Calls);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task BlankNameFailsBeforeLookup()
    {
        using var transport = new ForumLookupTestTransport();
        using var session = new QueuedWebSocket().CreateSession(transport);
        var users = new RecordingMessageUsers(42);
        var messages = new MessagesProtocol(new TiebaOperationDispatcher(session), users);

        var error = await Assert.ThrowsExactlyAsync<ArgumentException>(() => messages.SendMessageAsync(" ", "msg"));

        Assert.AreEqual("portraitOrUserName", error.ParamName);
        Assert.IsEmpty(users.Calls);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task ValidUserIsResolvedBeforeBlankContentFails()
    {
        using var transport = new ForumLookupTestTransport();
        using var session = new QueuedWebSocket().CreateSession(transport);
        using var cancellation = new CancellationTokenSource();
        var users = new RecordingMessageUsers(42);
        var messages = new MessagesProtocol(new TiebaOperationDispatcher(session), users);

        var error = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => messages.SendMessageAsync("name", "", cancellation.Token));

        Assert.AreEqual("content", error.ParamName);
        CollectionAssert.AreEqual(ExpectedPanelCalls, users.Calls);
        Assert.AreEqual(cancellation.Token, users.PanelToken);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task CurrentPanelMappingLeavesIdUnresolvedBeforeWebSocketInitialization()
    {
        const string panelPath = "/home/get/panel";
        using var transport = new ForumLookupTestTransport();
        using var session = new QueuedWebSocket().CreateSession(transport);
        var dispatcher = new TiebaOperationDispatcher(session);
        var users = new UserProtocol(dispatcher, new ForumIdentityResolver(dispatcher, new ForumInfoCache()));
        var messages = new MessagesProtocol(dispatcher, users);
        transport.ExpectJson(panelPath, """{"no":0,"data":{"name":"name","id":42,"user_id":42}}""",
            fields => Assert.AreEqual("name", fields["un"]));

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => messages.SendMessageAsync("name", "msg"));

        transport.AssertComplete(panelPath);
    }

    [TestMethod]
    public async Task ResolvedIdIsSentWithOriginalContentAndMessageIdReturned()
    {
        using var transport = new ForumLookupTestTransport();
        var ws = new QueuedWebSocket();
        using var session = ws.CreateSession(transport);
        var users = new RecordingMessageUsers(42);
        var messages = new MessagesProtocol(new TiebaOperationDispatcher(session), users);
        ws.Expect(1001, _ => new UpdateClientInfoResIdl
        {
            Error = new Error(),
            Data = new UpdateClientInfoResIdl.Types.DataRes
            {
                GroupInfo =
                {
                    new UpdateClientInfoResIdl.Types.DataRes.Types.GroupInfo
                    {
                        GroupId = 7, GroupType = 6, LastMsgId = 10
                    }
                }
            }
        });
        ws.Expect(205001, bytes =>
        {
            var request = CommitPersonalMsgReqIdl.Parser.ParseFrom(bytes).Data;
            Assert.AreEqual(42L, request.ToUid);
            Assert.AreEqual(" msg ", request.Content);
            Assert.AreEqual(1001L, request.RecordId);
            return new CommitPersonalMsgResIdl
            {
                Error = new Error(),
                Data = new CommitPersonalMsgResIdl.Types.DataRes { MsgId = 123 }
            };
        });

        var messageId = await messages.SendMessageAsync("name", " msg ");

        Assert.AreEqual(123L, messageId);
        CollectionAssert.AreEqual(ExpectedPanelCalls, users.Calls);
        ws.AssertComplete();
        transport.AssertComplete();
    }
}
