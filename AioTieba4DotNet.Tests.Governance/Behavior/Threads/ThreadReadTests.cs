#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Support.TransportFixtures;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

[TestClass]
public sealed class ThreadReadTests
{
    [TestMethod]
    [DataRow(TiebaTransportMode.Http, false, false)]
    [DataRow(TiebaTransportMode.WebSocketOnly, true, true)]
    [DataRow(TiebaTransportMode.Auto, true, false)]
    [DataRow(TiebaTransportMode.Auto, false, true)]
    public async Task ThreadsPreserveForumPageAndSort(TiebaTransportMode mode, bool byId, bool good)
    {
        var response = CreateValidThreadsResponse(ForumName, ForumId);
        var http = new RecordingHttpCore(response);
        var ws = CreateReadSocket(mode, http, response);
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = mode }, http, ws);
        var threads = CreateModule(session);

        var result = byId
            ? await threads.GetThreadsAsync((ulong)ForumId, 3, 17, ThreadSortType.Hot, good)
            : await threads.GetThreadsAsync(ForumName, 3, 17, ThreadSortType.Hot, good);

        Assert.AreEqual(ForumId, result.Forum.Fid);
        var payload = AssertRoute(mode, http, ws, "/c/f/frs/page", 301001);
        var data = FrsPageReqIdl.Parser.ParseFrom(payload).Data;
        Assert.AreEqual(ForumName, data.Kw);
        Assert.AreEqual(3, data.Pn);
        Assert.AreEqual(17, data.Rn);
        Assert.AreEqual(22, data.RnNeed);
        Assert.AreEqual(3, data.SortType);
        Assert.AreEqual(good ? 1 : 0, data.IsGood);
    }

    [TestMethod]
    public async Task ForumLookupFailurePropagatesBeforeThreadRead()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectDetail(ForumId, ForumId, ForumName, 403, "denied");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Threads.GetThreadsAsync((ulong)ForumId));

        Assert.AreEqual(403, error.Code);
        transport.AssertComplete(ForumLookupTestTransport.DetailPath);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http, true, false, false)]
    [DataRow(TiebaTransportMode.WebSocketOnly, false, true, true)]
    [DataRow(TiebaTransportMode.Auto, true, true, false)]
    [DataRow(TiebaTransportMode.Auto, false, true, true)]
    public async Task PostsPreservePaginationAndPreviewOptions(TiebaTransportMode mode,
        bool authorOnly, bool preview, bool sortByAgree)
    {
        var response = CreateValidPostsResponse(ForumName, ForumId, ThreadId, RootPostId, AuthorId);
        var http = new RecordingHttpCore(response);
        var ws = CreateReadSocket(mode, http, response);
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = mode }, http, ws);
        var threads = CreateModule(session);

        var result = await threads.GetPostsAsync(ThreadId, 5, 13, PostSortType.Desc,
            onlyThreadAuthor: authorOnly, withComments: preview, commentRn: 7, commentSortByAgree: sortByAgree);

        Assert.AreEqual(RootPostId, result.Objs[0].Pid);
        var payload = AssertRoute(mode, http, ws, "/c/f/pb/page", 302001);
        var data = PbPageReqIdl.Parser.ParseFrom(payload).Data;
        Assert.AreEqual(ThreadId, data.Kz);
        Assert.AreEqual(5, data.Pn);
        Assert.AreEqual(13, data.Rn);
        Assert.AreEqual(1, data.R);
        Assert.AreEqual(authorOnly ? 1 : 0, data.Lz);
        Assert.AreEqual(preview ? 1 : 0, data.WithFloor);
        Assert.AreEqual(7, data.FloorRn);
        Assert.AreEqual(sortByAgree ? 1 : 0, data.FloorSortType);
    }

    [TestMethod]
    [DataRow(TiebaTransportMode.Http, false)]
    [DataRow(TiebaTransportMode.WebSocketOnly, true)]
    [DataRow(TiebaTransportMode.Auto, false)]
    [DataRow(TiebaTransportMode.Auto, true)]
    public async Task CommentsPreserveTargetAndPage(TiebaTransportMode mode, bool isComment)
    {
        var response = CreateValidCommentsResponseWithoutError(ForumName, ForumId, ThreadId, RootPostId, AuthorId);
        var http = new RecordingHttpCore(response);
        var ws = CreateReadSocket(mode, http, response);
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = mode }, http, ws);
        var threads = CreateModule(session);

        var result = await threads.GetCommentsAsync(ThreadId, 987, 6, isComment);

        Assert.AreEqual(RootPostId, result.Post.Pid);
        var payload = AssertRoute(mode, http, ws, "/c/f/pb/floor", 302002);
        var data = PbFloorReqIdl.Parser.ParseFrom(payload).Data;
        Assert.AreEqual(ThreadId, data.Kz);
        Assert.AreEqual(6, data.Pn);
        Assert.AreEqual(isComment ? 987L : 0L, data.Spid);
        Assert.AreEqual(isComment ? 0L : 987L, data.Pid);
    }

    [TestMethod]
    public async Task AutomaticModePreservesServerErrorWithoutRetry()
    {
        var http = new RecordingHttpCore(CreateValidThreadsResponse(ForumName, ForumId));
        var ws = new RecordingWsCore(() => CreateWsResponse(
            new FrsPageResIdl { Error = new Error { Errorno = 403, Errmsg = "denied" } }.ToByteArray()));
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = TiebaTransportMode.Auto }, http, ws);
        var threads = CreateModule(session);

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(() => threads.GetThreadsAsync(ForumName));

        Assert.AreEqual(403, error.Code);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(0, http.SendAppProtoCount);
    }

    [TestMethod]
    public async Task WebSocketOnlyRejectsInvalidCommentPayloadWithoutHttpRetry()
    {
        var http = new RecordingHttpCore([]);
        var ws = new RecordingWsCore(() => CreateWsResponse([0xFF, 0x00]));
        using var session = new TiebaClientSession(new TiebaOptions { TransportMode = TiebaTransportMode.WebSocketOnly },
            http, ws);
        var threads = CreateModule(session);

        var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
            () => threads.GetCommentsAsync(ThreadId, RootPostId));

        Assert.IsInstanceOfType<InvalidProtocolBufferException>(error.InnerException);
        Assert.AreEqual(1, ws.SendCount);
        Assert.AreEqual(0, http.SendAppProtoCount);
    }

    [TestMethod]
    public async Task PreCanceledReadsReturnCanceledTasksWithoutLookupOrTransport()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var token = new CancellationToken(true);

        Task[] tasks =
        [
            client.Threads.GetThreadsAsync(ForumName, cancellationToken: token),
            client.Threads.GetThreadsAsync((ulong)ForumId, cancellationToken: token),
            client.Threads.GetPostsAsync(ThreadId, cancellationToken: token),
            client.Threads.GetCommentsAsync(ThreadId, RootPostId, cancellationToken: token)
        ];

        foreach (var task in tasks)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task);
            Assert.AreEqual(token, error.CancellationToken);
            Assert.IsTrue(task.IsCanceled);
        }
        transport.AssertComplete();
    }

    private static ThreadModule CreateModule(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        var cache = new ForumInfoCache();
        cache.SetForumName(ForumId, ForumName);
        var identities = new ForumIdentityResolver(dispatcher, cache);
        return new ThreadModule(new ThreadProtocol(dispatcher, identities, new ForumProtocol(dispatcher, identities)));
    }

    // Auto 样例让 WS 响应缺少 Payload，要求 HTTP 用同一份请求参数重试一次。
    private static RecordingWsCore CreateReadSocket(TiebaTransportMode mode, RecordingHttpCore http, byte[] response)
    {
        return new RecordingWsCore(() =>
        {
            Assert.AreEqual(0, http.SendAppProtoCount, "HTTP must not precede the WebSocket read.");
            return mode == TiebaTransportMode.Auto ? new WSRes() : CreateWsResponse(response);
        });
    }

    private static byte[] AssertRoute(TiebaTransportMode mode, RecordingHttpCore http, RecordingWsCore ws,
        string path, int command)
    {
        Assert.AreEqual(mode == TiebaTransportMode.Http ? 0 : 1, ws.ConnectCount);
        Assert.AreEqual(mode == TiebaTransportMode.Http ? 0 : 1, ws.SendCount);
        Assert.AreEqual(mode == TiebaTransportMode.WebSocketOnly ? 0 : 1, http.SendAppProtoCount);
        if (mode != TiebaTransportMode.Http)
            Assert.AreEqual(command, ws.LastCommand);
        if (mode == TiebaTransportMode.WebSocketOnly)
            return ws.LastWsData;
        Assert.AreEqual($"{path}?cmd={command}", http.LastUri?.PathAndQuery);
        if (mode == TiebaTransportMode.Auto)
            CollectionAssert.AreEqual(ws.LastWsData, http.LastAppProtoData);
        return http.LastAppProtoData;
    }
}
