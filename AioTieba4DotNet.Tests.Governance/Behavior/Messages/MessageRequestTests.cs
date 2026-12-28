#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Api;
using AioTieba4DotNet.Api.GetAts;
using AioTieba4DotNet.Api.GetGroupMsg;
using AioTieba4DotNet.Api.GetReplys;
using AioTieba4DotNet.Api.InitWebSocket;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Models.Users;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using GroupMsg = GetGroupMsgResIdl.Types.DataRes.Types.GroupMsg;
using InitialGroup = UpdateClientInfoResIdl.Types.DataRes.Types.GroupInfo;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Messages;

[TestClass]
public sealed class MessageRequestTests
{
    private const string MentionsPath = "/c/u/feed/atme";
    private const string RepliesPath = "/c/u/feed/replyme";

    [TestMethod]
    public async Task ShortCursorListPadsOnlyMissingIds()
    {
        var socket = new MessageTestWebSocket();
        socket.SetAccount(new SessionAccount(new string('b', 192)) { Cuid = "device" });
        socket.Expect(202003, _ => new GetGroupMsgResIdl { Error = new Error(), Data = new() });

        var groups = await new GetGroupMsg(socket).RequestAsync([31, 19], [7], 2);

        Assert.IsEmpty(groups);
        var sent = socket.Requests.Count;
        Assert.AreEqual(1, sent);
        var (command, encrypt, data, _) = socket.Requests.Single();
        Assert.AreEqual(202003, command);
        Assert.IsTrue(encrypt);
        var request = GetGroupMsgReqIdl.Parser.ParseFrom(data);
        Assert.AreEqual("device|com.baidu.tieba_mini12.35.1.0", request.Cuid);
        Assert.AreEqual("2", request.Data.Gettype);
        CollectionAssert.AreEqual(new long[] { 31, 19 }, request.Data.GroupMids.Select(g => g.GroupId).ToArray());
        var lastIds = request.Data.GroupMids.Select(g => g.LastMsgId).ToArray();
        CollectionAssert.AreEqual(new long[] { 7, 0 }, lastIds);
    }

    [TestMethod]
    public async Task ExtraCursorDoesNotCreateAnAdditionalGroup()
    {
        var socket = new MessageTestWebSocket();
        socket.SetAccount(new SessionAccount(new string('b', 192)));
        socket.Expect(202003, _ => GroupReply(11));

        var groups = await new GetGroupMsg(socket).RequestAsync([31], [7, 19], 1);

        AssertCursors(socket.Requests.Single().Data, "1", (31, 7));
        Assert.AreEqual(11L, groups.Single().Messages.Single().MsgId);
    }

    [TestMethod]
    public async Task MissingWebSocketAccountRejectsBothRequestsBeforeSending()
    {
        var socket = new MessageTestWebSocket();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => new InitWebSocket(socket).RequestAsync());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => new GetGroupMsg(socket).RequestAsync([31], [], 1));
        Assert.IsEmpty(socket.Requests);
        Assert.AreEqual(0, socket.ConnectionCount);
    }

    [TestMethod]
    public async Task WarmupDoesNotLoadGroupsAndFailedBootstrapRetriesOnNextRead()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        socket.Account!.Cuid = "device";
        var client = new ClientModule(new ClientProtocol(new TiebaOperationDispatcher(session)));
        var messages = CreateMessages(session);
        socket.Expect(1001, _ => new UpdateClientInfoResIdl { Error = new Error { Errorno = 87 } });
        socket.Expect(1001, _ => Bootstrap());
        socket.Expect(202003, _ => new GetGroupMsgResIdl { Error = new Error(), Data = new() });

        await client.InitWebSocketAsync();
        Assert.AreEqual(1, socket.ConnectionCount);
        Assert.AreEqual(TiebaSessionResourceState.Ready, session.CurrentState.WebSocketState);
        Assert.IsEmpty(socket.Requests);
        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => messages.GetGroupMessagesAsync());
        Assert.AreEqual(87, error.Code);
        Assert.HasCount(1, socket.Requests);
        Assert.IsEmpty(await messages.GetGroupMessagesAsync());

        CollectionAssert.AreEqual(new[] { (1001, false), (1001, false), (202003, true) },
            socket.Requests.Select(r => (r.Command, r.Encrypt)).ToArray());
        foreach (var request in socket.Requests.Take(2))
        {
            using var envelope = new CodedInputStream(request.Data);
            Assert.AreEqual(10u, envelope.ReadTag());
            Assert.AreEqual("device|com.baidu.tieba12.64.1.1", envelope.ReadString());
        }
        AssertCursors(socket.Requests[2].Data, "1", (31, 7), (19, 17));
        socket.AssertComplete();
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task FailedGroupReadDoesNotShiftEitherCursorOrReloadBootstrap()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        var messages = CreateMessages(session);
        socket.Expect(1001, _ => Bootstrap());
        socket.Expect(202003, _ => GroupReply(11));
        socket.Expect(202003, _ => GroupReply(99, 81));
        socket.Expect(202003, _ => GroupReply(12));
        socket.Expect(202003, _ => new GetGroupMsgResIdl { Error = new Error(), Data = new() });

        var first = await messages.GetGroupMessagesAsync([31], 2);
        Assert.AreEqual(11L, first.Single().Messages.Single().MsgId);
        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => messages.GetGroupMessagesAsync());
        Assert.AreEqual(81, error.Code);
        Assert.HasCount(3, socket.Requests);
        var next = await messages.GetGroupMessagesAsync([19, 31], 2);
        Assert.AreEqual(12L, next.Single().Messages.Single().MsgId);
        Assert.IsEmpty(await messages.GetGroupMessagesAsync());

        socket.AssertComplete();
        transport.AssertComplete();
        Assert.HasCount(5, socket.Requests);
        AssertCursors(socket.Requests[1].Data, "2", (31, 7));
        AssertCursors(socket.Requests[2].Data, "1", (31, 7), (19, 17));
        AssertCursors(socket.Requests[3].Data, "2", (19, 17), (31, 7));
        AssertCursors(socket.Requests[4].Data, "1", (31, 11), (19, 17));
    }

    [TestMethod]
    public async Task InboxCancellationAndPageValidationPrecedeAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        var options = new TiebaOptions();
        using var session = new TiebaClientSession(options, new HttpCore(options, transport.CreateClient("anon")), socket);
        var messages = CreateMessages(session);
        var token = new CancellationToken(canceled: true);

        foreach (var task in new Task[] { messages.GetAtsAsync(0, token), messages.GetRepliesAsync(0, token) })
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task);
            Assert.AreEqual(token, error.CancellationToken);
            Assert.IsTrue(task.IsCanceled);
        }
        foreach (var task in new Task[] { messages.GetAtsAsync(0), messages.GetRepliesAsync(-1) })
        {
            var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => task);
            Assert.AreEqual("pn", error.ParamName);
        }
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => messages.GetAtsAsync());
        await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(() => messages.GetRepliesAsync());
        Assert.AreEqual(0, socket.ConnectionCount);
        Assert.IsEmpty(socket.Requests);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task MentionsSendAuthenticatedPageAndReturnContentWithoutErrorFields()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        transport.ExpectJson(MentionsPath, """
            {"at_list":[{"content":"hello","post_id":41,"replyer":{"id":57}}],
             "page":{"current_page":3,"has_more":1}}
            """, fields =>
        {
            Assert.AreEqual(new string('b', 192), fields["BDUSS"]);
            Assert.AreEqual("12.64.1.1", fields["_client_version"]);
            Assert.AreEqual("3", fields["pn"]);
        });

        var mentions = await CreateMessages(session).GetAtsAsync(3);

        var mention = mentions.Single();
        Assert.AreEqual("hello", mention.Content);
        Assert.AreEqual(41L, mention.PostId);
        Assert.AreEqual(57L, mention.Replyer!.UserId);
        Assert.AreEqual(3, mentions.Page.CurrentPage);
        Assert.IsTrue(mentions.Page.HasMore);
        transport.AssertComplete(MentionsPath);
        Assert.AreEqual(0, socket.ConnectionCount);
    }

    [TestMethod]
    public async Task RawMentionsSendEmptyCredentialWithoutAccountAndSurfaceServerFailure()
    {
        using var transport = new ForumLookupTestTransport();
        using var http = new HttpCore(transport.CreateClient("raw"));
        transport.ExpectJson(MentionsPath, """{"error_code":43,"error_msg":"denied"}""", fields =>
        {
            Assert.IsEmpty(fields["BDUSS"]);
            Assert.AreEqual("1", fields["pn"]);
        });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => new GetAts(http).RequestAsync(1));

        Assert.AreEqual(43, error.Code);
        Assert.Contains("denied", error.Message);
        transport.AssertComplete(MentionsPath);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task HttpAndDefaultRawReplyRequestsUseSamePageAndCommand(bool raw)
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport, TiebaTransportMode.Http);
        transport.Expect(RepliesPath, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("http://tiebac.baidu.com/c/u/feed/replyme?cmd=303007", request.RequestUri!.AbsoluteUri);
            var body = await request.Content!.ReadAsByteArrayAsync(ct);
            var boundary = request.Content.Headers.ContentType!.Parameters.Single(p => p.Name == "boundary").Value!;
            var start = body.AsSpan().IndexOf("\r\n\r\n"u8) + 4;
            var end = body.AsSpan().LastIndexOf(Encoding.ASCII.GetBytes($"\r\n--{boundary.Trim('"')}--"));
            Assert.IsTrue(start >= 4 && end > start);
            AssertReplyRequest(body[start..end], "4");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ReplyPage().ToByteArray()) };
        });

        var replies = raw
            ? await new GetReplys(session.HttpCore, socket).RequestAsync(4)
            : await CreateMessages(session).GetRepliesAsync(4);

        AssertReplyPage(replies);
        transport.AssertComplete(RepliesPath);
        Assert.AreEqual(0, socket.ConnectionCount);
        Assert.IsEmpty(socket.Requests);
    }

    [TestMethod]
    public async Task RepliesPreferEncryptedWebSocketAndDoNotFallbackOnServerError()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        using var cancellation = new CancellationTokenSource();
        var messages = CreateMessages(session);
        socket.Expect(303007, _ => ReplyPage());
        socket.Expect(303007, _ => new ReplyMeResIdl { Error = new Error { Errorno = 39, Errmsg = "rejected" } });

        AssertReplyPage(await messages.GetRepliesAsync(4, cancellation.Token));
        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => messages.GetRepliesAsync());

        Assert.AreEqual(39, error.Code);
        Assert.Contains("rejected", error.Message);
        socket.AssertComplete();
        Assert.HasCount(2, socket.Requests);
        Assert.IsTrue(socket.Requests.All(r => r.Encrypt));
        Assert.AreEqual(cancellation.Token, socket.Requests[0].Token);
        AssertReplyRequest(socket.Requests[0].Data, "4");
        AssertReplyRequest(socket.Requests[1].Data, "1");
        transport.AssertComplete();
    }

    [TestMethod]
    public void CustomErrorFieldsOverrideDefaultFieldsAndMissingMessagesStayEmpty()
    {
        var error = Assert.ThrowsExactly<TieBaServerException>(() =>
            ApiResponseValidator.ParseJsonBody("""{"error_code":0,"no":27,"msg":"blocked"}""", "no", "msg"));
        Assert.AreEqual(27, error.Code);
        Assert.Contains("blocked", error.Message);

        var missing = Assert.ThrowsExactly<TieBaServerException>(() =>
            ApiResponseValidator.ParseJsonBody("""{"error_code":28}"""));
        Assert.AreEqual(28, missing.Code);
        var absent = Assert.ThrowsExactly<TieBaServerException>(() => ApiResponseValidator.CheckError(28, null));
        Assert.AreEqual(28, absent.Code);
        Assert.AreEqual(new TieBaServerException(28, string.Empty).Message, missing.Message);
        Assert.AreEqual(missing.Message, absent.Message);
    }

    private static void AssertReplyRequest(byte[] body, string page)
    {
        var request = ReplyMeReqIdl.Parser.ParseFrom(body).Data;
        Assert.AreEqual(page, request.Pn);
        Assert.AreEqual(new string('b', 192), request.Common.BDUSS);
        Assert.AreEqual("12.64.1.1", request.Common.ClientVersion);
    }

    private static ReplyMeResIdl ReplyPage() => new()
    {
        Error = new Error(),
        Data = new()
        {
            Page = new Page { CurrentPage = 4, HasPrev = 1 },
            ReplyList =
            {
                new ReplyMeResIdl.Types.DataRes.Types.ReplyList
                {
                    PostId = 71, QuotePid = 59, Content = "reply", Replyer = new User { Id = 8 }
                }
            }
        }
    };

    private static void AssertReplyPage(ReplyMessages replies)
    {
        var reply = replies.Single();
        Assert.AreEqual(71L, reply.PostId);
        Assert.AreEqual(59L, reply.QuotePostId);
        Assert.AreEqual("reply", reply.Content);
        Assert.AreEqual(8L, reply.Replyer!.UserId);
        Assert.AreEqual(4, replies.Page.CurrentPage);
        Assert.IsTrue(replies.Page.HasPrevious);
    }

    private static MessagesModule CreateMessages(TiebaClientSession session) =>
        new(new MessagesProtocol(new TiebaOperationDispatcher(session), new RecordingMessageUsers(0)));

    private static UpdateClientInfoResIdl Bootstrap() => new()
    {
        Error = new Error(),
        Data = new()
        {
            GroupInfo =
            {
                new InitialGroup { GroupId = 31, GroupType = 6, LastMsgId = 7 },
                new InitialGroup { GroupId = 19, GroupType = 2, LastMsgId = 17 }
            }
        }
    };

    private static GetGroupMsgResIdl GroupReply(long messageId, int error = 0) => new()
    {
        Error = new Error { Errorno = error },
        Data = new()
        {
            GroupInfo =
            {
                new GroupMsg
                {
                    GroupInfo = new() { GroupId = 31, GroupType = 6 },
                    MsgList = { new GroupMsg.Types.MsgInfo { MsgId = messageId, Content = "hello" } }
                }
            }
        }
    };

    private static void AssertCursors(byte[] body, string getType, params (long, long)[] expected)
    {
        var request = GetGroupMsgReqIdl.Parser.ParseFrom(body).Data;
        Assert.AreEqual(getType, request.Gettype);
        CollectionAssert.AreEqual(expected, request.GroupMids.Select(g => (g.GroupId, g.LastMsgId)).ToArray());
    }
}
