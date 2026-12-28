#nullable enable
using System.Threading.Tasks;
using AioTieba4DotNet.Api.GetComments;
using AioTieba4DotNet.Api.GetThreadPosts;
using AioTieba4DotNet.Api.GetThreads;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.WebSockets;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Behavior.Threads.ThreadReadFixtures;
using static AioTieba4DotNet.Tests.Governance.Support.TransportFixtures;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class ThreadWebSocketDirectContractTests
{
    [TestMethod]
    public async Task GetThreadsRequestWsAsyncEmptyPayloadRaisesWebSocketTransportFailure()
    {
        var httpCore = new RecordingHttpCore(CreateValidThreadsResponse(ForumName, ForumId));
        var wsCore = new RecordingWsCore(static () => new WSRes
        {
            Payload = new WSRes.Types.Payload { Data = ByteString.Empty }
        });
        var api = new GetThreads(httpCore, wsCore);

        var exception = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
            () => api.RequestWsAsync(ForumName, 1, 10, (int)ThreadSortType.Reply, 0));

        Assert.AreEqual(0, httpCore.SendAppProtoCount, "Direct WS execution must not touch HTTP fallback helpers.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
        Assert.Contains("empty get-threads payload", exception.Message);
    }

    [TestMethod]
    public async Task GetThreadsRequestHttpAndWsAsyncUseSameUpstreamCompatiblePayload()
    {
        var responseBytes = CreateValidThreadsResponse(ForumName, ForumId);
        var httpCore = new RecordingHttpCore(responseBytes);
        var wsCore = new RecordingWsCore(() => CreateWsResponse(responseBytes));
        var api = new GetThreads(httpCore, wsCore);

        var httpThreads = await api.RequestHttpAsync(ForumName, 1, 10, (int)ThreadSortType.Reply, 0);
        var wsThreads = await api.RequestWsAsync(ForumName, 1, 10, (int)ThreadSortType.Reply, 0);

        CollectionAssert.AreEqual(httpCore.LastAppProtoData, wsCore.LastWsData,
            "HTTP and WS get-threads must share the same upstream-compatible protobuf payload.");

        var request = FrsPageReqIdl.Parser.ParseFrom(httpCore.LastAppProtoData);
        Assert.AreEqual(2, request.Data.Common.ClientType);
        Assert.AreEqual(Const.MainVersion, request.Data.Common.ClientVersion);
        Assert.AreEqual(ForumName, request.Data.Kw);
        Assert.AreEqual(0, request.Data.Pn, "Upstream parity expects page 1 to normalize to protobuf pn=0.");
        Assert.AreEqual(10, request.Data.Rn);
        Assert.AreEqual(15, request.Data.RnNeed);
        Assert.AreEqual(0, request.Data.IsGood);
        Assert.AreEqual((int)ThreadSortType.Reply, request.Data.SortType);
        Assert.AreEqual(0, request.Data.LoadType,
            "Get-threads should not send the extra load_type=1 workaround field.");

        Assert.AreEqual(ForumName, httpThreads.Forum.Fname);
        Assert.AreEqual(ForumName, wsThreads.Forum.Fname);
        Assert.AreEqual(ForumId, httpThreads.Forum.Fid);
        Assert.AreEqual(ForumId, wsThreads.Forum.Fid);
    }

    [TestMethod]
    public async Task GetThreadsRequestWsAsyncValidPayloadReturnsThreadsWithoutHttpFallback()
    {
        var responseBytes = CreateValidThreadsResponse(ForumName, ForumId);
        var httpCore = new RecordingHttpCore(responseBytes);
        var wsCore = new RecordingWsCore(() => CreateWsResponse(responseBytes));
        var api = new GetThreads(httpCore, wsCore);

        var threads = await api.RequestWsAsync(ForumName, 1, 10, (int)ThreadSortType.Reply, 0);

        Assert.AreEqual(ForumName, threads.Forum.Fname);
        Assert.AreEqual(ForumId, threads.Forum.Fid);
        Assert.AreEqual(0, httpCore.SendAppProtoCount, "A valid WS get-threads response must not rely on HTTP fallback.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
    }

    [TestMethod]
    public async Task GetThreadsRequestWsAsyncInvalidPayloadRaisesWebSocketTransportFailure()
    {
        var httpCore = new RecordingHttpCore(CreateValidThreadsResponse(ForumName, ForumId));
        var wsCore = new RecordingWsCore(static () => new WSRes
        {
            Payload = new WSRes.Types.Payload
            {
                Data = ByteString.CopyFrom(new byte[] { 0xFF, 0x00, 0x7F })
            }
        });
        var api = new GetThreads(httpCore, wsCore);

        var exception = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
            () => api.RequestWsAsync(ForumName, 1, 10, (int)ThreadSortType.Reply, 0));

        Assert.AreEqual(0, httpCore.SendAppProtoCount, "Direct WS execution must not touch HTTP fallback helpers.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
        Assert.Contains("invalid get-threads payload", exception.Message);
    }

    [TestMethod]
    public async Task GetThreadsRequestWsAsyncServerErrorPreservesServerFailure()
    {
        var httpCore = new RecordingHttpCore(CreateValidThreadsResponse(ForumName, ForumId));
        var wsCore = new RecordingWsCore(static () => new WSRes
        {
            Payload = new WSRes.Types.Payload
            {
                Data = ByteString.CopyFrom(new FrsPageResIdl
                {
                    Error = new Error { Errorno = 4, Errmsg = "forum denied" },
                    Data = new FrsPageResIdl.Types.DataRes()
                }.ToByteArray())
            }
        });
        var api = new GetThreads(httpCore, wsCore);

        var exception = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => api.RequestWsAsync(ForumName, 1, 10, (int)ThreadSortType.Reply, 0));

        Assert.AreEqual(4, exception.Code);
        Assert.AreEqual(0, httpCore.SendAppProtoCount, "Server-side WS failures must not be silently retried in the API-only path.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
    }

    [TestMethod]
    public async Task GetPostsRequestHttpAndWsAsyncUseSameUpstreamCompatiblePayload()
    {
        var responseBytes = CreateValidPostsResponse(ForumName, ForumId, ThreadId, RootPostId, AuthorId);
        var httpCore = new RecordingHttpCore(responseBytes);
        var wsCore = new RecordingWsCore(() => CreateWsResponse(responseBytes));
        var account = new SessionAccount(ValidBduss, string.Empty);
        httpCore.SetAccount(account);
        wsCore.SetAccount(account);
        var api = new GetThreadPosts(httpCore, wsCore);

        var httpPosts = await api.RequestHttpAsync(ThreadId, 1, 1, (int)PostSortType.Hot, true, true, 2, true);
        var wsPosts = await api.RequestWsAsync(ThreadId, 1, 1, (int)PostSortType.Hot, true, true, 2, true);

        CollectionAssert.AreEqual(httpCore.LastAppProtoData, wsCore.LastWsData,
            "HTTP and WS get-posts must share the same upstream-compatible protobuf payload.");

        var request = PbPageReqIdl.Parser.ParseFrom(httpCore.LastAppProtoData);
        Assert.AreEqual(2, request.Data.Common.ClientType);
        Assert.AreEqual(Const.MainVersion, request.Data.Common.ClientVersion);
        Assert.AreEqual(ValidBduss, request.Data.Common.BDUSS);
        Assert.AreEqual(ThreadId, request.Data.Kz);
        Assert.AreEqual(1, request.Data.Pn);
        Assert.AreEqual(2, request.Data.Rn, "Get-posts should clamp rn to at least 2 to match upstream behavior.");
        Assert.AreEqual((int)PostSortType.Hot, request.Data.R);
        Assert.AreEqual(1, request.Data.Lz);
        Assert.AreEqual(1, request.Data.WithFloor);
        Assert.AreEqual(2, request.Data.FloorRn);
        Assert.AreEqual(1, request.Data.FloorSortType);

        await api.RequestWsAsync(ThreadId, 1, 10, (int)PostSortType.Asc, false, false, 2, true);
        var requestWithoutPreviewComments = PbPageReqIdl.Parser.ParseFrom(wsCore.LastWsData);
        Assert.IsEmpty(requestWithoutPreviewComments.Data.Common.BDUSS,
            "Get-posts should only carry BDUSS when preview comments are requested.");
        Assert.AreEqual(0, requestWithoutPreviewComments.Data.WithFloor);
        Assert.AreEqual(10, requestWithoutPreviewComments.Data.Rn);
        Assert.AreEqual(0, requestWithoutPreviewComments.Data.R);
        Assert.AreEqual(0, requestWithoutPreviewComments.Data.Lz);
        Assert.AreEqual(2, requestWithoutPreviewComments.Data.FloorRn);
        Assert.AreEqual(1, requestWithoutPreviewComments.Data.FloorSortType);

        Assert.AreEqual(ThreadId, httpPosts.Thread.Tid);
        Assert.AreEqual(ThreadId, wsPosts.Thread.Tid);
        Assert.AreEqual(RootPostId, httpPosts.Objs[0].Pid);
        Assert.AreEqual(RootPostId, wsPosts.Objs[0].Pid);
        Assert.AreEqual(ForumName, httpPosts.Forum.Fname);
        Assert.AreEqual(ForumName, wsPosts.Forum.Fname);
        Assert.AreEqual(ForumId, httpPosts.Forum.Fid);
        Assert.AreEqual(ForumId, wsPosts.Forum.Fid);
    }

    [TestMethod]
    public async Task GetPostsRequestWsAsyncValidPayloadReturnsPostsWithoutHttpFallback()
    {
        var responseBytes = CreateValidPostsResponse(ForumName, ForumId, ThreadId, RootPostId, AuthorId);
        var httpCore = new RecordingHttpCore(responseBytes);
        var wsCore = new RecordingWsCore(() => CreateWsResponse(responseBytes));
        var api = new GetThreadPosts(httpCore, wsCore);

        var posts = await api.RequestWsAsync(ThreadId, 1, 10, (int)PostSortType.Hot, false, false, 0, false);

        Assert.AreEqual(ThreadId, posts.Thread.Tid);
        Assert.AreEqual(RootPostId, posts.Objs[0].Pid);
        Assert.AreEqual(ForumName, posts.Forum.Fname);
        Assert.AreEqual(ForumId, posts.Forum.Fid);
        Assert.AreEqual(0, httpCore.SendAppProtoCount, "A valid WS get-posts response must not rely on HTTP fallback.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
    }

    [TestMethod]
    public async Task GetPostsRequestWsAsyncEmptyPayloadRaisesWebSocketTransportFailure()
    {
        var httpCore = new RecordingHttpCore(CreateValidPostsResponse(ForumName, ForumId, ThreadId, RootPostId, AuthorId));
        var wsCore = new RecordingWsCore(static () => new WSRes
        {
            Payload = new WSRes.Types.Payload { Data = ByteString.Empty }
        });
        var api = new GetThreadPosts(httpCore, wsCore);

        var exception = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
            () => api.RequestWsAsync(ThreadId, 1, 10, (int)PostSortType.Hot, false, false, 0, false));

        Assert.AreEqual(0, httpCore.SendAppProtoCount, "Direct WS execution must not touch HTTP fallback helpers.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
        Assert.Contains("empty get-posts payload", exception.Message);
    }

    [TestMethod]
    public async Task GetPostsRequestWsAsyncInvalidPayloadRaisesWebSocketTransportFailure()
    {
        var httpCore = new RecordingHttpCore(CreateValidPostsResponse(ForumName, ForumId, ThreadId, RootPostId, AuthorId));
        var wsCore = new RecordingWsCore(static () => new WSRes
        {
            Payload = new WSRes.Types.Payload
            {
                Data = ByteString.CopyFrom(new byte[] { 0xFF, 0x00, 0x7F })
            }
        });
        var api = new GetThreadPosts(httpCore, wsCore);

        var exception = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
            () => api.RequestWsAsync(ThreadId, 1, 10, (int)PostSortType.Hot, false, false, 0, false));

        Assert.AreEqual(0, httpCore.SendAppProtoCount, "Direct WS execution must not touch HTTP fallback helpers.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
        Assert.Contains("invalid get-posts payload", exception.Message);
    }

    [TestMethod]
    public async Task GetPostsRequestWsAsyncServerErrorPreservesServerFailure()
    {
        var httpCore = new RecordingHttpCore(CreateValidPostsResponse(ForumName, ForumId, ThreadId, RootPostId, AuthorId));
        var wsCore = new RecordingWsCore(static () => new WSRes
        {
            Payload = new WSRes.Types.Payload
            {
                Data = ByteString.CopyFrom(new PbPageResIdl
                {
                    Error = new Error { Errorno = 4, Errmsg = "thread denied" },
                    Data = new PbPageResIdl.Types.DataRes()
                }.ToByteArray())
            }
        });
        var api = new GetThreadPosts(httpCore, wsCore);

        var exception = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => api.RequestWsAsync(ThreadId, 1, 10, (int)PostSortType.Hot, false, false, 0, false));

        Assert.AreEqual(4, exception.Code);
        Assert.AreEqual(0, httpCore.SendAppProtoCount, "Server-side WS failures must not be silently retried in the API-only path.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
    }

    [TestMethod]
    public async Task GetCommentsRequestWsAsyncPayloadWithoutErrorReturnsCommentsWithoutHttpFallback()
    {
        var responseBytes = CreateValidCommentsResponseWithoutError(ForumName, ForumId, ThreadId, RootPostId, AuthorId);
        var httpCore = new RecordingHttpCore(responseBytes);
        var wsCore = new RecordingWsCore(() => CreateWsResponse(responseBytes));
        var api = new GetComments(httpCore, wsCore);

        var comments = await api.RequestWsAsync(ThreadId, RootPostId, 1, false);

        Assert.AreEqual(ThreadId, comments.Thread.Tid);
        Assert.AreEqual(RootPostId, comments.Post.Pid);
        Assert.AreEqual(ForumName, comments.Forum.Fname);
        Assert.AreEqual(ForumId, comments.Forum.Fid);
        Assert.IsEmpty(comments.Objs);
        Assert.AreEqual(0, httpCore.SendAppProtoCount,
            "A valid WS get-comments response without an error field must not rely on HTTP fallback.");
        Assert.AreEqual(1, wsCore.SendCount, "Direct WS execution should send exactly one websocket request.");
    }

    [TestMethod]
    [DataRow(false, RootPostId, 0L)]
    [DataRow(true, 0L, RootPostId)]
    public async Task GetCommentsUsesSameLocationAndPageOnBothTransports(bool isComment, long pid, long spid)
    {
        var response = CreateValidCommentsResponseWithoutError(ForumName, ForumId, ThreadId, RootPostId, AuthorId);
        var http = new RecordingHttpCore(response);
        var ws = new RecordingWsCore(() => CreateWsResponse(response));
        var account = new SessionAccount(ValidBduss, string.Empty);
        http.SetAccount(account);
        ws.SetAccount(account);
        var api = new GetComments(http, ws);

        var httpResult = await api.RequestHttpAsync(ThreadId, RootPostId, 4, isComment);
        var wsResult = await api.RequestWsAsync(ThreadId, RootPostId, 4, isComment);

        CollectionAssert.AreEqual(http.LastAppProtoData, ws.LastWsData);
        var data = PbFloorReqIdl.Parser.ParseFrom(http.LastAppProtoData).Data;
        Assert.AreEqual(ValidBduss, data.Common.BDUSS);
        Assert.AreEqual(ThreadId, data.Kz);
        Assert.AreEqual(4, data.Pn);
        Assert.AreEqual(pid, data.Pid);
        Assert.AreEqual(spid, data.Spid);
        Assert.AreEqual(RootPostId, httpResult.Post.Pid);
        Assert.AreEqual(RootPostId, wsResult.Post.Pid);
    }

    [TestMethod]
    public async Task GetCommentsEmptyPayloadIsATransportFailure()
    {
        var http = new RecordingHttpCore([]);
        var ws = new RecordingWsCore(() => CreateWsResponse([]));
        var api = new GetComments(http, ws);

        var error = await Assert.ThrowsExactlyAsync<TiebaWebSocketUnavailableException>(
            () => api.RequestWsAsync(ThreadId, RootPostId, 1, false));

        Assert.Contains("empty get-comments payload", error.Message);
        Assert.AreEqual(0, http.SendAppProtoCount);
        Assert.AreEqual(1, ws.SendCount);
    }

    [TestMethod]
    public async Task GetCommentsBusinessErrorIsPreservedOnBothTransports()
    {
        var response = new PbFloorResIdl { Error = new Error { Errorno = 403, Errmsg = "denied" } }.ToByteArray();
        var http = new RecordingHttpCore(response);
        var ws = new RecordingWsCore(() => CreateWsResponse(response));
        var api = new GetComments(http, ws);

        var httpError = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => api.RequestHttpAsync(ThreadId, RootPostId, 1, false));
        var wsError = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => api.RequestWsAsync(ThreadId, RootPostId, 1, false));

        Assert.AreEqual(403, httpError.Code);
        Assert.AreEqual(403, wsError.Code);
        Assert.AreEqual(1, http.SendAppProtoCount);
        Assert.AreEqual(1, ws.SendCount);
    }
}
