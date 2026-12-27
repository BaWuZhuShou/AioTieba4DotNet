using AioTieba4DotNet.Api.GetComments;
using AioTieba4DotNet.Api.GetThreadPosts;
using AioTieba4DotNet.Api.GetThreads;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Models.Threads;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Protocols;

internal sealed class ThreadReads(TiebaOperationDispatcher dispatcher, IForumIdentityResolver identities)
{
    internal async Task<Threads> GetThreadsAsync(string fname, int pn, int rn, ThreadSortType sort, bool isGood,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<Threads>(
                nameof(GetThreadsAsync),
                TiebaOperationCapabilities.WebSocketPreferred(),
                (session, ct) => new GetThreads(session.HttpCore, session.WsCore)
                    .RequestHttpAsync(fname, pn, rn, (int)sort, isGood ? 1 : 0, ct),
                (session, ct) => new GetThreads(session.HttpCore, session.WsCore)
                    .RequestWsAsync(fname, pn, rn, (int)sort, isGood ? 1 : 0, ct)),
            cancellationToken);
    }

    internal async Task<Threads> GetThreadsAsync(ulong fid, int pn, int rn, ThreadSortType sort, bool isGood,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fname = await identities.GetFnameAsync(fid, cancellationToken);
        return await GetThreadsAsync(fname, pn, rn, sort, isGood, cancellationToken);
    }

    internal async Task<Posts> GetPostsAsync(long tid, int pn, int rn, PostSortType sort, bool onlyThreadAuthor,
        bool withComments, int commentRn, bool commentSortByAgree, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<Posts>(
                nameof(GetPostsAsync),
                TiebaOperationCapabilities.WebSocketPreferred(),
                (session, ct) => new GetThreadPosts(session.HttpCore, session.WsCore)
                    .RequestHttpAsync(tid, pn, rn, (int)sort, onlyThreadAuthor, withComments, commentRn,
                        commentSortByAgree, ct),
                (session, ct) => new GetThreadPosts(session.HttpCore, session.WsCore)
                    .RequestWsAsync(tid, pn, rn, (int)sort, onlyThreadAuthor, withComments, commentRn,
                        commentSortByAgree, ct)),
            cancellationToken);
    }

    internal async Task<Comments> GetCommentsAsync(long tid, long pid, int pn, bool isComment,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<Comments>(
                nameof(GetCommentsAsync),
                TiebaOperationCapabilities.WebSocketPreferred(),
                (session, ct) => new GetComments(session.HttpCore, session.WsCore).RequestHttpAsync(tid, pid, pn,
                    isComment, ct),
                (session, ct) => new GetComments(session.HttpCore, session.WsCore).RequestWsAsync(tid, pid, pn,
                    isComment, ct)),
            cancellationToken);
    }
}
