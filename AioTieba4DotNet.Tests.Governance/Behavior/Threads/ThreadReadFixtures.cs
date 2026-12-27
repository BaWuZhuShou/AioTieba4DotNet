#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Transport;
using Google.Protobuf;
using SessionAccount = AioTieba4DotNet.Session.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

internal static class ThreadReadFixtures
{
    internal const string ForumName = "地下城与勇士";
    internal const int ForumId = 246810;
    internal const long ThreadId = 1357911;
    internal const long RootPostId = 2468022;
    internal const long AuthorId = 11223344;
    internal static readonly string ValidBduss = new('b', 192);

    internal static WSRes CreateWsResponse(byte[] responseBytes)
    {
        return new WSRes
        {
            Payload = new WSRes.Types.Payload { Data = ByteString.CopyFrom(responseBytes) }
        };
    }

    internal static byte[] CreateValidThreadsResponse(string forumName, long forumId)
    {
        return new FrsPageResIdl
        {
            Error = new Error { Errorno = 0, Errmsg = string.Empty },
            Data = new FrsPageResIdl.Types.DataRes
            {
                Forum = new FrsPageResIdl.Types.DataRes.Types.ForumInfo
                {
                    Id = forumId,
                    Name = forumName,
                    FirstClass = "游戏",
                    SecondClass = "网游",
                    MemberNum = 1,
                    ThreadNum = 0,
                    PostNum = 0
                },
                Page = new Page
                {
                    PageSize = 10,
                    CurrentPage = 1,
                    TotalCount = 0,
                    TotalPage = 1,
                    HasMore = 0,
                    HasPrev = 0
                },
                NavTabInfo = new FrsPageResIdl.Types.DataRes.Types.NavTabInfo(),
                ForumRule = new FrsPageResIdl.Types.DataRes.Types.ForumRuleStatus { HasForumRule = 0 }
            }
        }.ToByteArray();
    }

    internal static byte[] CreateValidPostsResponse(string forumName, long forumId, long threadId, long rootPostId,
        long authorId)
    {
        return new PbPageResIdl
        {
            Error = new Error { Errorno = 0, Errmsg = string.Empty },
            Data = new PbPageResIdl.Types.DataRes
            {
                Forum = new SimpleForum
                {
                    Id = forumId,
                    Name = forumName,
                    FirstClass = "游戏",
                    SecondClass = "网游",
                    MemberNum = 1,
                    PostNum = 1
                },
                Page = new Page
                {
                    PageSize = 10,
                    CurrentPage = 1,
                    TotalCount = 1,
                    TotalPage = 1,
                    HasMore = 0,
                    HasPrev = 0
                },
                Thread = new ThreadInfo
                {
                    Id = threadId,
                    FirstPostId = rootPostId,
                    AuthorId = authorId,
                    Title = "测试主题",
                    ReplyNum = 1,
                    ViewNum = 1
                },
                PostList =
                {
                    new global::Post
                    {
                        Id = rootPostId,
                        AuthorId = authorId,
                        Floor = 1,
                        SubPostNumber = 0,
                        Time = 1
                    }
                }
            }
        }.ToByteArray();
    }

    internal static byte[] CreateValidCommentsResponseWithoutError(string forumName, long forumId, long threadId,
        long rootPostId, long authorId)
    {
        return new PbFloorResIdl
        {
            Data = new PbFloorResIdl.Types.DataRes
            {
                Forum = new SimpleForum
                {
                    Id = forumId,
                    Name = forumName,
                    FirstClass = "游戏",
                    SecondClass = "网游",
                    MemberNum = 1,
                    PostNum = 1
                },
                Page = new Page
                {
                    PageSize = 10,
                    CurrentPage = 1,
                    TotalCount = 0,
                    TotalPage = 1,
                    HasMore = 0,
                    HasPrev = 0
                },
                Thread = new ThreadInfo
                {
                    Id = threadId,
                    FirstPostId = rootPostId,
                    AuthorId = authorId,
                    Title = "测试主题",
                    ReplyNum = 1,
                    ViewNum = 1
                },
                Post = new global::Post
                {
                    Id = rootPostId,
                    AuthorId = authorId,
                    Floor = 1,
                    SubPostNumber = 0,
                    Time = 1
                }
            }
        }.ToByteArray();
    }

    internal sealed class RecordingHttpCore(byte[] responseBytes) : ITiebaHttpCore
    {
        public SessionAccount? Account { get; private set; }

        public HttpClient HttpClient => throw new NotSupportedException();

        public byte[] LastAppProtoData { get; private set; } = [];

        public Uri? LastUri { get; private set; }

        public int SendAppProtoCount { get; private set; }

        public void SetAccount(SessionAccount newAccount)
        {
            Account = newAccount;
        }

        public Task<string> SendAsync(Func<HttpRequestMessage> requestFactory, bool allowRetry = false,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<string> SendAppFormAsync(Uri uri, List<KeyValuePair<string, string>> data,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<byte[]> SendAppProtoAsync(Uri uri, byte[] data, CancellationToken cancellationToken = default)
        {
            LastUri = uri;
            SendAppProtoCount++;
            LastAppProtoData = (byte[])data.Clone();
            return Task.FromResult(responseBytes);
        }

        public Task<string> SendWebGetAsync(Uri uri, List<KeyValuePair<string, string>> parameters,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<string> SendWebFormAsync(Uri uri, List<KeyValuePair<string, string>> data,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }

    internal sealed class RecordingWsCore(Func<WSRes> responseFactory) : ITiebaWsCore
    {
        public SessionAccount? Account { get; private set; }

        public int ConnectCount { get; private set; }

        public byte[] LastWsData { get; private set; } = [];

        public int LastCommand { get; private set; }

        public int SendCount { get; private set; }

        public void SetAccount(SessionAccount newAccount)
        {
            Account = newAccount;
        }

        public Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            ConnectCount++;
            return Task.CompletedTask;
        }

        public Task SendAsync(WSReq req, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<WSRes> SendAsync(int cmd, byte[] data, bool encrypt = true,
            CancellationToken cancellationToken = default)
        {
            LastCommand = cmd;
            SendCount++;
            LastWsData = (byte[])data.Clone();
            return Task.FromResult(responseFactory());
        }

        public async IAsyncEnumerable<WSRes> ListenAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task CloseAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
