using AioTieba4DotNet.Api.AddBlacklistOld;
using AioTieba4DotNet.Api.DelBlacklistOld;
using AioTieba4DotNet.Api.FollowUser;
using AioTieba4DotNet.Api.GetBlacklist;
using AioTieba4DotNet.Api.GetBlacklistOld;
using AioTieba4DotNet.Api.GetFans;
using AioTieba4DotNet.Api.GetFollows;
using AioTieba4DotNet.Api.RemoveFan;
using AioTieba4DotNet.Api.SetBlacklist;
using AioTieba4DotNet.Api.UnfollowUser;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Models.Users;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Protocols;

internal sealed class UserRelations(TiebaOperationDispatcher dispatcher)
{
    internal async Task<bool> FollowAsync(string portrait, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(FollowAsync),
                TiebaOperationCapabilities.HttpOnly(true, true),
                (session, ct) => new FollowUser(session.HttpCore).RequestAsync(portrait, ct)),
            cancellationToken);
    }

    internal async Task<bool> UnfollowAsync(string portrait, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(UnfollowAsync),
                TiebaOperationCapabilities.HttpOnly(true, true),
                (session, ct) => new UnfollowUser(session.HttpCore).RequestAsync(portrait, ct)),
            cancellationToken);
    }

    internal async Task<UserList> GetFollowsAsync(long userId, int pn, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateUserId(userId);
        ValidatePageNumber(pn);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<UserList>(
                nameof(GetFollowsAsync),
                TiebaOperationCapabilities.HttpOnly(),
                (session, ct) => new GetFollows(session.HttpCore).RequestAsync(userId, pn, ct)),
            cancellationToken);
    }

    internal async Task<UserList> GetFansAsync(long userId, int pn, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateUserId(userId);
        ValidatePageNumber(pn);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<UserList>(
                nameof(GetFansAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new GetFans(session.HttpCore).RequestAsync(userId, pn, ct)),
            cancellationToken);
    }

    internal async Task<BlacklistUsers> GetBlacklistAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<BlacklistUsers>(
                nameof(GetBlacklistAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new GetBlacklist(session.HttpCore).RequestAsync(ct)),
            cancellationToken);
    }

    internal async Task<BlacklistOldUsers> GetBlacklistOldAsync(int pn, int rn,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePageNumber(pn);
        ValidatePageSize(rn);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<BlacklistOldUsers>(
                nameof(GetBlacklistOldAsync),
                TiebaOperationCapabilities.WebSocketPreferred(true),
                (session, ct) => new GetBlacklistOld(session.HttpCore, session.WsCore).RequestHttpAsync(pn, rn, ct),
                (session, ct) => new GetBlacklistOld(session.HttpCore, session.WsCore).RequestWsAsync(pn, rn, ct)),
            cancellationToken);
    }

    internal async Task<bool> SetBlacklistAsync(long userId, BlacklistType type,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateUserId(userId);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(SetBlacklistAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new SetBlacklist(session.HttpCore).RequestAsync(userId, type, ct)),
            cancellationToken);
    }

    internal async Task<bool> AddBlacklistOldAsync(long userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateUserId(userId);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(AddBlacklistOldAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new AddBlacklistOld(session.HttpCore).RequestAsync(userId, ct)),
            cancellationToken);
    }

    internal async Task<bool> RemoveBlacklistOldAsync(long userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateUserId(userId);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(RemoveBlacklistOldAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new DelBlacklistOld(session.HttpCore).RequestAsync(userId, ct)),
            cancellationToken);
    }

    internal async Task<bool> RemoveFanAsync(long userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateUserId(userId);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(RemoveFanAsync),
                TiebaOperationCapabilities.HttpOnly(true, true),
                (session, ct) => new RemoveFan(session.HttpCore).RequestAsync(userId, ct)),
            cancellationToken);
    }

    private static void ValidateUserId(long userId)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId), userId, "User id must be positive.");
    }

    private static void ValidatePageNumber(int pn)
    {
        if (pn <= 0)
            throw new ArgumentOutOfRangeException(nameof(pn), pn, "Page number must be positive.");
    }

    private static void ValidatePageSize(int rn)
    {
        if (rn <= 0)
            throw new ArgumentOutOfRangeException(nameof(rn), rn, "Page size must be positive.");
    }
}
