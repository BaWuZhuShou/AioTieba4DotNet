#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Modules;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Behavior.Messages;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Http;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

[TestClass]
public sealed class ForumDiscoveryRequestTests
{
    private const string SearchPath = "/c/s/searchpost";
    private const string ReplyPath = "/c/f/frs/page";
    private const string SquarePath = "/c/f/forum/getForumSquare";
    private const string ImageUrl = "https://images.example/sample.png?size=raw";
    private static readonly string Bduss = new('b', 192);

    [TestMethod]
    public async Task ImageBytesRequireContentTypeEvenWhenUrlAndSignatureSuggestPng()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        using var stream = new MemoryStream([137, 80, 78, 71, 13, 10, 26, 10]);
        ExpectImage(transport, stream, HttpStatusCode.OK);

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => client.Forums.GetImageBytesAsync(ImageUrl));

        Assert.IsFalse(stream.CanRead);
        transport.AssertComplete("/sample.png");
    }

    [TestMethod]
    public async Task ImageBytesReportHttpFailureBeforeCheckingContentTypeAndReleaseResponse()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        using var stream = new MemoryStream([1, 2, 3]);
        ExpectImage(transport, stream, HttpStatusCode.ServiceUnavailable);

        var error = await Assert.ThrowsExactlyAsync<TiebaTransportException>(
            () => client.Forums.GetImageBytesAsync(ImageUrl));

        Assert.Contains("503", error.Message);
        Assert.IsFalse(stream.CanRead);
        transport.AssertComplete("/sample.png");
    }

    [TestMethod]
    public async Task ImageBytesSurviveResponseDisposalWithoutDecodingDimensions()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        using var stream = new MemoryStream([137, 80, 78, 71]);
        ExpectImage(transport, stream, HttpStatusCode.OK, "image/png; charset=utf-8");

        var bytes = await client.Forums.GetImageBytesAsync(ImageUrl);

        Assert.IsFalse(stream.CanRead);
        CollectionAssert.AreEqual(new byte[] { 137, 80, 78, 71 }, bytes.Data);
        transport.AssertComplete("/sample.png");
    }

    [TestMethod]
    public async Task ExactSearchPreservesEncodedQueryFieldOrderAndThreadFilterAfterNameResolution()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectDetail(17, 17, "A+B");
        transport.Expect(SearchPath, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("http://tiebac.baidu.com/c/s/searchpost", request.RequestUri!.AbsoluteUri);
            var form = await request.Content!.ReadAsStringAsync(ct);
            Assert.StartsWith("_client_version=12.64.1.1&kw=A%2BB&only_thread=1&pn=2&rn=13&sm=2&word=C%23+%26+D&sign=",
                form);
            return JsonResponse("""
                {"error_code":0,"post_list":[{"title":"match","content":"summary","fname":"A+B",
                  "tid":4294967301,"pid":18,"author":{"name_show":"author"},"is_floor":0,"time":513}],
                 "page":{"current_page":2,"page_size":13,"total_page":4,"total_count":40,"has_more":1,"has_prev":1}}
                """);
        });

        var page = await client.Forums.SearchExactAsync(17, "C# & D", 2, 13, ForumSearchType.Relation, true);

        var match = page.Single();
        Assert.AreEqual(("A+B", 4294967301L, 18L), (match.Fname, match.Tid, match.Pid));
        Assert.AreEqual(("match", "summary", "author"), (match.Title, match.Text, match.ShowName));
        Assert.IsFalse(match.IsComment);
        Assert.AreEqual((2, 13, 40), (page.Page.CurrentPage, page.Page.PageSize, page.Page.TotalCount));
        Assert.IsTrue(page.HasMore);
        Assert.IsTrue(page.Page.HasPrevious);
        transport.AssertComplete(DetailPath, SearchPath);
    }

    [TestMethod]
    public async Task SearchByNameDefaultsToAllPostsAndDistinguishesNoMatchesFromFailure()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.ExpectJson(SearchPath, SuccessBody, fields =>
        {
            Assert.AreEqual("sample", fields["kw"]);
            Assert.AreEqual("搜索", fields["word"]);
            Assert.AreEqual("0", fields["only_thread"]);
            Assert.AreEqual("0", fields["sm"]);
            Assert.AreEqual("1", fields["pn"]);
            Assert.AreEqual("30", fields["rn"]);
        });
        transport.ExpectJson(SearchPath, """{"error_code":47,"error_msg":"denied"}""");

        var empty = await client.Forums.SearchExactAsync("sample", "搜索");
        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => client.Forums.SearchExactAsync("sample", "other"));

        Assert.IsEmpty(empty);
        Assert.IsFalse(empty.HasMore);
        Assert.AreEqual(47, error.Code);
        transport.AssertComplete(SearchPath, SearchPath);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(101)]
    public async Task ReplyPageRejectsSizesOutsideOneToOneHundredBeforeSortOrTransport(int size)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();

        var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => client.Forums.GetLastReplyersAsync("sample", rn: size, sort: (ThreadSortType)99));

        Assert.AreEqual("rn", error.ParamName);
        Assert.AreEqual(size, error.ActualValue);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task CancellationStopsNameResolutionForIdQueries()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;
        var token = new CancellationToken(true);

        Task[] queries =
        [
            forums.SearchExactAsync(17, "query", cancellationToken: token),
            forums.GetLastReplyersAsync(17, cancellationToken: token),
            forums.GetRankForumsAsync(17, cancellationToken: token),
            forums.GetMemberUsersAsync(17, cancellationToken: token)
        ];
        foreach (var query in queries)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => query);
            Assert.AreEqual(token, error.CancellationToken);
        }
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task UnknownSearchRankAndReplyOrdersFailBeforeTransport()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var forums = client.Forums;

        var search = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => forums.SearchExactAsync("sample", "text", searchType: (ForumSearchType)99));
        var rank = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => forums.GetRankForumsAsync("sample", rankType: (ForumRankType)99));
        var reply = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => forums.GetLastReplyersAsync("sample", sort: (ThreadSortType)99));

        Assert.AreEqual("searchType", search.ParamName);
        Assert.AreEqual("rankType", rank.ParamName);
        Assert.AreEqual("sort", reply.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task FirstReplyPageUsesZeroOnHttpAndMapsAuthorSeparatelyFromLastReplyer()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var response = new FrsPageResIdl4lp
        {
            Error = new Error(),
            Data = new FrsPageResIdl4lp.Types.DataRes
            {
                Forum = new FrsPageResIdl4lp.Types.DataRes.Types.ForumInfo { Id = 17, Name = "sample" },
                Page = new Page { PageSize = 30, HasMore = 1 },
                ThreadList =
                {
                    new ThreadInfo
                    {
                        Id = 51, FirstPostId = 125, Title = "topic",
                        Author = new User { Id = 8, Name = "owner" },
                        LastReplyer = new User { Id = 9, Name = "reply" }
                    }
                }
            }
        };
        ExpectProto(transport, ReplyPath, 301001, body =>
        {
            var data = FrsPageReqIdl4lp.Parser.ParseFrom(body).Data;
            Assert.AreEqual("sample", data.Kw);
            Assert.AreEqual((2, "6.0.1"), (data.Common.ClientType, data.Common.ClientVersion));
            Assert.AreEqual((0, 30, 35, 6, 0), (data.Pn, data.Rn, data.RnNeed, data.SortType, data.IsGood));
        }, response);

        var page = await client.Forums.GetLastReplyersAsync("sample");

        var thread = page.Single();
        Assert.AreEqual((17UL, "sample", 51L, 125L), (thread.Fid, thread.Fname, thread.Tid, thread.Pid));
        Assert.AreEqual((8L, "owner"), (thread.AuthorId, thread.User.ShowName));
        Assert.AreEqual((9L, "reply"), (thread.LastReplyer.UserId, thread.LastReplyer.ShowName));
        Assert.AreEqual((1, 30), (page.Page.CurrentPage, page.Page.PageSize));
        Assert.IsTrue(page.HasMore);
        Assert.IsFalse(page.Page.HasPrevious);
        transport.AssertComplete(ReplyPath);
    }

    [TestMethod]
    public async Task ReplyQueryByIdUsesWebSocketAndPreservesMissingPageFlags()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        using var source = new CancellationTokenSource();
        transport.ExpectDetail(17, 17, "sample");
        socket.Expect(301001, _ => new FrsPageResIdl4lp { Error = new Error(), Data = new() });

        var forums = CreateForums(session);
        var page = await forums.GetLastReplyersAsync(17, 3, 100, ThreadSortType.Create, true, source.Token);

        var request = socket.Requests.Single();
        Assert.AreEqual(source.Token, request.Token);
        var data = FrsPageReqIdl4lp.Parser.ParseFrom(request.Data).Data;
        Assert.AreEqual("sample", data.Kw);
        Assert.AreEqual((2, "6.0.1"), (data.Common.ClientType, data.Common.ClientVersion));
        Assert.AreEqual((3, 100, 105, 1, 1), (data.Pn, data.Rn, data.RnNeed, data.SortType, data.IsGood));
        Assert.IsEmpty(page);
        Assert.AreEqual((0, 0), (page.Page.CurrentPage, page.Page.PageSize));
        // 兼容现有映射，缺少 page 时两个可空标志与 0 比较均为不相等。
        Assert.IsTrue(page.HasMore);
        Assert.IsTrue(page.Page.HasPrevious);
        Assert.AreEqual(1, socket.ConnectionCount);
        socket.AssertComplete();
        transport.AssertComplete(DetailPath);
    }

    [TestMethod]
    public async Task ReplyServiceErrorDoesNotFallBackToHttp()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        socket.Expect(301001, _ => new FrsPageResIdl4lp { Error = new Error { Errorno = 28, Errmsg = "forbidden" } });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => CreateForums(session).GetLastReplyersAsync("sample", rn: 1));

        Assert.AreEqual(28, error.Code);
        Assert.Contains("forbidden", error.Message);
        Assert.AreEqual(1, FrsPageReqIdl4lp.Parser.ParseFrom(socket.Requests.Single().Data).Data.Rn);
        socket.AssertComplete();
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task SquareQueryUsesAuthenticatedWebSocketAndMapsForumCounts()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        using var source = new CancellationTokenSource();
        socket.Expect(309653, _ => new GetForumSquareResIdl
        {
            Error = new Error(),
            Data = new GetForumSquareResIdl.Types.DataRes
            {
                Page = new Page { CurrentPage = 3, PageSize = 14, TotalPage = 3, HasPrev = 1 },
                ForumInfo =
                {
                    new GetForumSquareResIdl.Types.DataRes.Types.RecommendForumInfo
                    {
                        ForumId = 17, ForumName = "sample", MemberCount = 15, ThreadCount = 83, IsLike = 1
                    }
                }
            }
        });

        var page = await CreateForums(session).GetSquareForumsAsync("乐器", 3, 14, source.Token);

        var request = socket.Requests.Single();
        Assert.AreEqual(source.Token, request.Token);
        Assert.IsTrue(request.Encrypt);
        var data = GetForumSquareReqIdl.Parser.ParseFrom(request.Data).Data;
        Assert.AreEqual((Bduss, "12.64.1.1"), (data.Common.BDUSS, data.Common.ClientVersion));
        Assert.AreEqual(("乐器", 3, 14), (data.ClassName, data.Pn, data.Rn));
        var forum = page.Single();
        Assert.AreEqual((17UL, "sample", 15, 83), (forum.Fid, forum.Fname, forum.MemberNum, forum.PostNum));
        Assert.IsTrue(forum.IsFollowed);
        Assert.AreEqual((3, 14), (page.Page.CurrentPage, page.Page.PageSize));
        Assert.IsFalse(page.HasMore);
        Assert.IsTrue(page.Page.HasPrevious);
        Assert.AreEqual(1, socket.ConnectionCount);
        socket.AssertComplete();
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task SquareQueryFallsBackOnceAfterWebSocketConnectFailsAndKeepsDefaultPage()
    {
        using var transport = new ForumLookupTestTransport();
        var connects = 0;
        var socket = new TransportParityRecordingWsCore(_ =>
        {
            connects++;
            return Task.FromException(new WebSocketException());
        });
        var options = new TiebaOptions { Bduss = Bduss, TransportMode = TiebaTransportMode.Auto };
        using var session = new TiebaClientSession(options,
            new HttpCore(options, transport.CreateClient("square")), socket);
        ExpectProto(transport, SquarePath, 309653, body =>
        {
            Assert.AreEqual(1, connects);
            var data = GetForumSquareReqIdl.Parser.ParseFrom(body).Data;
            Assert.AreEqual((Bduss, "12.64.1.1"), (data.Common.BDUSS, data.Common.ClientVersion));
            Assert.AreEqual(("乐器", 1, 20), (data.ClassName, data.Pn, data.Rn));
        }, new GetForumSquareResIdl
        {
            Error = new Error(),
            Data = new GetForumSquareResIdl.Types.DataRes { Page = new Page { CurrentPage = 1, PageSize = 20 } }
        });

        var page = await CreateForums(session).GetSquareForumsAsync("乐器");

        Assert.IsEmpty(page);
        Assert.AreEqual((1, 20), (page.Page.CurrentPage, page.Page.PageSize));
        Assert.IsFalse(page.HasMore);
        Assert.IsFalse(page.Page.HasPrevious);
        Assert.AreEqual(1, connects);
        transport.AssertComplete(SquarePath);
    }

    [TestMethod]
    public async Task SquareServiceErrorStopsBeforeMappingAndDoesNotFallBackToHttp()
    {
        using var transport = new ForumLookupTestTransport();
        var socket = new MessageTestWebSocket();
        using var session = socket.CreateSession(transport);
        socket.Expect(309653, _ => new GetForumSquareResIdl { Error = new Error { Errorno = 31 } });

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => CreateForums(session).GetSquareForumsAsync("乐器"));

        Assert.AreEqual(31, error.Code);
        Assert.HasCount(1, socket.Requests);
        socket.AssertComplete();
        transport.AssertComplete();
    }

    private static void ExpectImage(ForumLookupTestTransport transport, Stream stream, HttpStatusCode status,
        string? contentType = null)
    {
        transport.Expect("/sample.png", (request, _) =>
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual(ImageUrl, request.RequestUri!.AbsoluteUri);
            Assert.AreEqual("tieba.baidu.com", request.Headers.GetValues("Referer").Single());
            var content = new StreamContent(stream);
            if (contentType is not null) content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
            return Task.FromResult(new HttpResponseMessage(status) { Content = content });
        });
    }

    private static ForumModule CreateForums(TiebaClientSession session)
    {
        var dispatcher = new TiebaOperationDispatcher(session);
        var resolver = new ForumIdentityResolver(dispatcher, new ForumInfoCache());
        return new ForumModule(new ForumProtocol(dispatcher, resolver));
    }

    private static void ExpectProto(ForumLookupTestTransport transport, string path, int command,
        Action<byte[]> inspect, IMessage response)
    {
        transport.Expect(path, async (request, ct) =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual($"http://tiebac.baidu.com{path}?cmd={command}", request.RequestUri!.AbsoluteUri);
            Assert.AreEqual("protobuf", request.Headers.GetValues("x_bd_data_type").Single());
            var body = await request.Content!.ReadAsByteArrayAsync(ct);
            var boundary = request.Content.Headers.ContentType!.Parameters.Single(p => p.Name == "boundary").Value!;
            var start = body.AsSpan().IndexOf("\r\n\r\n"u8) + 4;
            var end = body.AsSpan().LastIndexOf(Encoding.ASCII.GetBytes($"\r\n--{boundary.Trim('"')}--"));
            Assert.IsTrue(start >= 4 && end > start);
            inspect(body[start..end]);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(response.ToByteArray())
            };
        });
    }
}
