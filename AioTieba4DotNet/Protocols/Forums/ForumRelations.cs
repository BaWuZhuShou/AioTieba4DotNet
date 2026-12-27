using AioTieba4DotNet.Api.LikeForum;
using AioTieba4DotNet.Api.UndislikeForum;
using AioTieba4DotNet.Api.UnlikeForum;
using AioTieba4DotNet.Transport;
using DislikeForumApi = AioTieba4DotNet.Api.DislikeForum.DislikeForum;

namespace AioTieba4DotNet.Protocols;

internal sealed class ForumRelations(TiebaOperationDispatcher dispatcher, IForumIdentityResolver identities)
{
    internal async Task<bool> FollowAsync(ulong fid, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateForumId(fid);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(FollowAsync),
                TiebaOperationCapabilities.HttpOnly(true, true),
                (session, ct) => new LikeForum(session.HttpCore).RequestAsync(fid, ct)),
            cancellationToken);
    }

    internal async Task<bool> FollowAsync(string fname, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await dispatcher.EnsureCanExecuteAsync(nameof(FollowAsync),
            TiebaOperationCapabilities.HttpOnly(true, true), cancellationToken);

        var fid = await identities.GetFidAsync(fname, cancellationToken);
        return await FollowAsync(fid, cancellationToken);
    }

    internal async Task<bool> UnfollowAsync(ulong fid, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateForumId(fid);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(UnfollowAsync),
                TiebaOperationCapabilities.HttpOnly(true, true),
                (session, ct) => new UnlikeForum(session.HttpCore).RequestAsync(fid, ct)),
            cancellationToken);
    }

    internal async Task<bool> UnfollowAsync(string fname, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await dispatcher.EnsureCanExecuteAsync(nameof(UnfollowAsync),
            TiebaOperationCapabilities.HttpOnly(true, true), cancellationToken);

        var fid = await identities.GetFidAsync(fname, cancellationToken);
        return await UnfollowAsync(fid, cancellationToken);
    }

    internal async Task<bool> DislikeAsync(ulong fid, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateForumId(fid);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(DislikeAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new DislikeForumApi(session.HttpCore).RequestAsync(fid, ct)),
            cancellationToken);
    }

    internal async Task<bool> DislikeAsync(string fname, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await dispatcher.EnsureCanExecuteAsync(nameof(DislikeAsync),
            TiebaOperationCapabilities.HttpOnly(true), cancellationToken);

        var fid = await identities.GetFidAsync(fname, cancellationToken);
        return await DislikeAsync(fid, cancellationToken);
    }

    internal async Task<bool> UndislikeAsync(ulong fid, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateForumId(fid);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(UndislikeAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new UndislikeForum(session.HttpCore).RequestAsync(fid, ct)),
            cancellationToken);
    }

    internal async Task<bool> UndislikeAsync(string fname, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await dispatcher.EnsureCanExecuteAsync(nameof(UndislikeAsync),
            TiebaOperationCapabilities.HttpOnly(true), cancellationToken);

        var fid = await identities.GetFidAsync(fname, cancellationToken);
        return await UndislikeAsync(fid, cancellationToken);
    }

    private static void ValidateForumId(ulong fid)
    {
        if (fid == 0)
            throw new ArgumentOutOfRangeException(nameof(fid), fid, "Forum id must be positive.");
    }
}
