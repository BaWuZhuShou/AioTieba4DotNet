using AioTieba4DotNet.Api.DelPosts;
using AioTieba4DotNet.Api.DelThreads;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Protocols;

internal sealed class ThreadBatchDeletion(TiebaOperationDispatcher dispatcher, IForumIdentityResolver identities)
{
    internal async Task<bool> DelThreadsAsync(string fname, IReadOnlyList<long> tids, bool block,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateBatchIds(nameof(tids), tids);

        await dispatcher.EnsureCanExecuteAsync(nameof(DelThreadsAsync),
            TiebaOperationCapabilities.HttpOnly(true, true), cancellationToken);

        var fid = await identities.GetFidAsync(fname, cancellationToken);
        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(DelThreadsAsync),
                TiebaOperationCapabilities.HttpOnly(true, true),
                (session, ct) => new DelThreads(session.HttpCore).RequestAsync(fid, tids, block, ct)),
            cancellationToken);
    }

    internal async Task<bool> DelPostsAsync(string fname, long tid, IReadOnlyList<long> pids, bool block,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateBatchIds(nameof(pids), pids);

        await dispatcher.EnsureCanExecuteAsync(nameof(DelPostsAsync),
            TiebaOperationCapabilities.HttpOnly(true, true), cancellationToken);

        var fid = await identities.GetFidAsync(fname, cancellationToken);
        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(DelPostsAsync),
                TiebaOperationCapabilities.HttpOnly(true, true),
                (session, ct) => new DelPosts(session.HttpCore).RequestAsync(fid, tid, pids, block, ct)),
            cancellationToken);
    }

    private static void ValidateBatchIds(string parameterName, IReadOnlyList<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
            throw new ArgumentException("At least one target id is required.", parameterName);

        if (ids.Count > 30)
            throw new ArgumentOutOfRangeException(parameterName, ids.Count,
                "Tieba batch moderation operations support at most 30 ids per request.");

        if (ids.Any(static id => id <= 0))
            throw new ArgumentOutOfRangeException(parameterName, ids, "Target ids must be positive.");
    }
}
