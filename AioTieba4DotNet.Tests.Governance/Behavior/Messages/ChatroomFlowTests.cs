#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Models.Users;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Chatrooms;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Messages;

[TestClass]
public sealed class ChatroomFlowTests
{
    private const string LevelPath = "/c/f/forum/getLevelInfo";
    private const string SyncPath = "/c/s/sync";
    private const string Text = " offline message ";

    [TestMethod]
    public async Task MissingPortraitRetriesOnceAndRetainsDuplicateMentions()
    {
        using var client = new ChatroomClient();
        using var cancellation = new CancellationTokenSource();
        client.Account.ClientId = "old-client";
        client.ExpectLevel();
        client.Users.Profiles.Enqueue(Profile("first", " "));
        client.Users.Profiles.Enqueue(Profile("second", "portrait-2"));
        client.Users.Profiles.Enqueue(Profile("third", "portrait-3"));
        client.ExpectSync();

        var result = await client.Messages.SendChatroomMessageAsync(37, 42, Text, [9L, 9L],
            cancellationToken: cancellation.Token);

        Assert.IsTrue(result);
        client.AssertCalls("self", "level", "profile:9", "profile:9", "profile:9", "sync", "send");
        client.Transport.AssertComplete(LevelPath, SyncPath);
        var request = client.Sent;
        Assert.AreSame(client.Account, request.Account);
        Assert.AreEqual("new-client", request.Account.ClientId);
        Assert.AreEqual("new-sample", request.Account.SampleId);
        Assert.AreSame(client.Users.SelfInfo, request.SelfInfo);
        Assert.AreEqual(12, request.ForumLevel.UserLevel);
        Assert.AreEqual(37L, request.ChatroomId);
        Assert.AreEqual(42UL, request.ForumId);
        Assert.AreEqual(Text, request.Text);
        Assert.AreEqual(-1, request.RobotCode);
        var description = request.ToString()!;
        Assert.DoesNotContain(Text, description);
        Assert.DoesNotContain(client.Account.Bduss, description);
        Assert.DoesNotContain(client.Users.SelfInfo.UserName, description);
        Assert.IsNotNull(request.Mentions);
        CollectionAssert.AreEqual(new ChatroomMention[]
        {
            new(9, "second", "portrait-2", 0), new(9, "third", "portrait-3", 1)
        }, request.Mentions.ToArray());
        Assert.AreEqual(cancellation.Token, client.SendToken);
        Assert.HasCount(4, client.Users.QueryTokens);
        Assert.IsTrue(client.Users.QueryTokens.All(token => token == cancellation.Token));
    }

    [TestMethod]
    public async Task BlankNicknameRetriesOnlyOnceEvenIfSecondProfileIsIncomplete()
    {
        using var client = new ChatroomClient();
        client.Account.SampleId = "old-sample";
        client.ExpectLevel();
        client.Users.Profiles.Enqueue(Profile(" ", "portrait"));
        client.Users.Profiles.Enqueue(Profile("", "replacement"));
        client.Users.Profiles.Enqueue(Profile("another", "portrait-4", 4));
        client.ExpectSync();

        await client.Messages.SendChatroomMessageAsync(37, 42, Text, [9, 4], 73);

        client.AssertCalls("self", "level", "profile:9", "profile:9", "profile:4", "sync", "send");
        client.Transport.AssertComplete(LevelPath, SyncPath);
        CollectionAssert.AreEqual(new ChatroomMention[]
        {
            new(9, "", "replacement", 0), new(4, "another", "portrait-4", 1)
        }, client.Sent.Mentions!.ToArray());
        Assert.AreEqual(73, client.Sent.RobotCode);
        Assert.AreEqual("new-client", client.Sent.Account.ClientId);
        Assert.AreEqual("new-sample", client.Sent.Account.SampleId);
    }

    [TestMethod]
    public async Task EmptyMentionsAndReadyIdentifiersSkipProfilesAndSyncAndPreserveFalseResult()
    {
        using var client = new ChatroomClient { SendResult = Task.FromResult(false) };
        client.Session.UpdateClientIdentifiers("client", "sample");
        client.ExpectLevel();

        var result = await client.Messages.SendChatroomMessageAsync(37, 42, Text, []);

        Assert.IsFalse(result);
        Assert.IsNull(client.Sent.Mentions);
        client.AssertCalls("self", "level", "send");
        client.Transport.AssertComplete(LevelPath);
    }

    [TestMethod]
    public async Task MentionOverflowStopsAfterLevelBeforeProfileOrSync()
    {
        using var client = new ChatroomClient();
        client.ExpectLevel();

        await Assert.ThrowsExactlyAsync<OverflowException>(
            () => client.Messages.SendChatroomMessageAsync(37, 42, Text, [int.MaxValue + 1L]));

        client.AssertCalls("self", "level");
        client.Transport.AssertComplete(LevelPath);
    }

    [TestMethod]
    public async Task LevelFailureSkipsProfilesSyncAndSend()
    {
        using var client = new ChatroomClient();
        client.ExpectLevel(error: 123);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Messages.SendChatroomMessageAsync(37, 42, Text, [9]));

        Assert.AreEqual(123, error.Code);
        client.AssertCalls("self", "level");
        client.Transport.AssertComplete(LevelPath);
    }

    [TestMethod]
    public async Task SendFailureIsNotRetried()
    {
        var failure = new TiebaProtocolException("send failed");
        using var client = new ChatroomClient { SendResult = Task.FromException<bool>(failure) };
        client.ExpectLevel();
        client.ExpectSync();

        var observed = await Assert.ThrowsExactlyAsync<TiebaProtocolException>(
            () => client.Messages.SendChatroomMessageAsync(37, 42, Text));

        Assert.AreSame(failure, observed);
        client.AssertCalls("self", "level", "sync", "send");
        Assert.IsNull(client.Sent.Mentions);
        Assert.AreEqual("new-client", client.Session.CurrentState.ClientId);
        Assert.AreEqual("new-sample", client.Session.CurrentState.SampleId);
        client.Transport.AssertComplete(LevelPath, SyncPath);
    }

    [TestMethod]
    public async Task CancellationAndArgumentValidationPrecedeQueries()
    {
        using var client = new ChatroomClient();
        var messages = client.Messages;
        var token = new CancellationToken(canceled: true);

        var canceled = messages.SendChatroomMessageAsync(0, 0, "", [0], cancellationToken: token);
        var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => canceled);
        Assert.AreEqual(token, error.CancellationToken);
        Assert.IsTrue(canceled.IsCanceled);
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.SendChatroomMessageAsync(0, 0, "", [0]),
            "chatroomId");
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.SendChatroomMessageAsync(37, 0, "", [0]),
            "forumId");
        await AssertArgumentAsync<ArgumentException>(messages.SendChatroomMessageAsync(37, 42, " ", [0]), "text");
        await AssertArgumentAsync<ArgumentOutOfRangeException>(messages.SendChatroomMessageAsync(37, 42, Text, [9, 0]),
            "atUserIds");
        client.AssertCalls();
        client.Transport.AssertComplete();
    }

    [TestMethod]
    public async Task MissingCredentialsStopBeforeSelfQuery()
    {
        using var transport = new ForumLookupTestTransport();
        using var session = new TiebaClientSession(new TiebaOptions(), transport.CreateClient("anonymous"));
        var users = new RecordingMessageUsers(0);
        var messages = new MessagesProtocol(new TiebaOperationDispatcher(session), users);

        var error = await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => messages.SendChatroomMessageAsync(37, 42, Text));

        Assert.Contains(nameof(messages.SendChatroomMessageAsync), error.Message);
        Assert.IsEmpty(users.Calls);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task MissingSelfInfoIsRejectedBeforeConnecting()
    {
        using var client = new ChatroomClient();
        client.Session.UpdateClientIdentifiers("client", "sample");
        client.ExpectLevel();
        var boundary = new RejectChatroomIo();
        var users = new RecordingMessageUsers(0) { SelfInfo = null! };
        var messages = new MessagesProtocol(new TiebaOperationDispatcher(client.Session), users,
            boundary.CreateSender().SendMessageAsync);

        await AssertArgumentAsync<ArgumentNullException>(messages.SendChatroomMessageAsync(37, 42, Text), "selfInfo");

        boundary.AssertUnused();
        client.Transport.AssertComplete(LevelPath);
    }

    [TestMethod]
    public async Task DefaultSenderValidatesMissingSelfInfoBeforeObservingLateCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        // 最后一次资料查询返回前取消。即使前置校验退化，连接也会收到已取消的令牌。
        var users = new RecordingMessageUsers(0) { SelfInfo = null!, BeforeProfileReturn = cancellation.Cancel };
        using var client = new ChatroomClient(users);
        client.Session.UpdateClientIdentifiers("client", "sample");
        client.ExpectLevel();
        users.Profiles.Enqueue(Profile("name", "portrait"));
        var messages = new MessagesModule(new MessagesProtocol(new TiebaOperationDispatcher(client.Session), users));

        await AssertArgumentAsync<ArgumentNullException>(
            messages.SendChatroomMessageAsync(37, 42, Text, [9], cancellationToken: cancellation.Token), "selfInfo");

        Assert.IsTrue(cancellation.IsCancellationRequested);
        Assert.AreEqual(cancellation.Token, users.QueryTokens.Last());
        client.AssertCalls("self", "level", "profile:9");
        client.Transport.AssertComplete(LevelPath);
    }

    [TestMethod]
    public async Task MissingSampleIdIsRejectedBeforeConnecting()
    {
        var boundary = new RejectChatroomIo();
        var sender = boundary.CreateSender();
        var request = new ChatroomSendRequest(new SessionAccount(), new UserInfo(), new ForumLevelInfo(),
            37, 42, Text, null, -1);
        var error = await Assert.ThrowsExactlyAsync<TiebaConfigurationException>(
            () => sender.SendMessageAsync(request, CancellationToken.None));

        Assert.Contains(nameof(SessionAccount.SampleId), error.Message);
        boundary.AssertUnused();
    }

    private sealed class RejectChatroomIo
    {
        private int _connections;
        private int _tokenClients;

        internal BlcpChatroomSender CreateSender() => new(new ChatroomConnectionOptions(IPAddress.Loopback.ToString(), 0)
        {
            CreateTcpClient = () =>
            {
                _connections++;
                throw new AssertFailedException("前置校验失败时不应建立连接。");
            },
            CreateTokenClient = () =>
            {
                _tokenClients++;
                throw new AssertFailedException("前置校验失败时不应获取令牌。");
            }
        });

        internal void AssertUnused()
        {
            Assert.AreEqual(0, _connections);
            Assert.AreEqual(0, _tokenClients);
        }
    }

    private static UserInfoPf Profile(string nickname, string portrait, long userId = 9) => new()
    {
        UserId = userId, NickNameNew = nickname, Portrait = portrait, VImage = new VirtualImagePf()
    };

    private static async Task AssertArgumentAsync<T>(Task task, string parameter) where T : ArgumentException
    {
        var error = await Assert.ThrowsExactlyAsync<T>(() => task);
        Assert.AreEqual(parameter, error.ParamName);
    }

    private sealed class ChatroomClient : IDisposable
    {
        internal ForumLookupTestTransport Transport { get; } = new();
        internal RecordingMessageUsers Users { get; }
        private MessageTestWebSocket Socket { get; } = new();
        internal TiebaClientSession Session { get; }
        internal SessionAccount Account => Socket.Account!;
        internal MessagesModule Messages { get; }
        internal Task<bool> SendResult { get; init; } = Task.FromResult(true);
        internal CancellationToken SendToken { get; private set; }
        internal ChatroomSendRequest Sent { get; private set; } = null!;

        internal ChatroomClient(RecordingMessageUsers? users = null)
        {
            Users = users ?? new RecordingMessageUsers(0);
            Session = Socket.CreateSession(Transport);
            Messages = new MessagesModule(new MessagesProtocol(new TiebaOperationDispatcher(Session), Users,
                (request, token) =>
                {
                    Users.Calls.Add("send");
                    SendToken = token;
                    Sent = request;
                    return SendResult;
                }));
        }

        internal void ExpectLevel(int error = 0)
        {
            Transport.Expect(LevelPath, async (request, ct) =>
            {
                Users.Calls.Add("level");
                var body = await request.Content!.ReadAsByteArrayAsync(ct);
                var boundary = request.Content.Headers.ContentType!.Parameters.Single(p => p.Name == "boundary").Value!;
                var start = body.AsSpan().IndexOf("\r\n\r\n"u8) + 4;
                var end = body.AsSpan().LastIndexOf(Encoding.ASCII.GetBytes($"\r\n--{boundary.Trim('"')}--"));
                var protobuf = GetLevelInfoReqIdl.Parser.ParseFrom(body[start..end]);
                Assert.AreEqual(42L, protobuf.Data.ForumId);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new GetLevelInfoResIdl
                    {
                        Error = new Error { Errorno = error },
                        Data = new GetLevelInfoResIdl.Types.DataRes { UserLevel = 12 }
                    }.ToByteArray())
                };
            });
        }

        internal void ExpectSync() => Transport.ExpectJson(SyncPath,
            """{"error_code":0,"client":{"client_id":"new-client"},"wl_config":{"sample_id":"new-sample"}}""",
            _ => Users.Calls.Add("sync"));

        internal void AssertCalls(params string[] calls)
        {
            CollectionAssert.AreEqual(calls, Users.Calls);
            Assert.AreEqual(0, Socket.ConnectionCount);
        }

        public void Dispose()
        {
            Session.Dispose();
            Transport.Dispose();
        }
    }
}
