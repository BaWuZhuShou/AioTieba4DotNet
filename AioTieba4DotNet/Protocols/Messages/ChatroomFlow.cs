using AioTieba4DotNet.Api.GetForumLevel;
using AioTieba4DotNet.Api.Sync;
using AioTieba4DotNet.Models.Users;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Chatrooms;

namespace AioTieba4DotNet.Protocols;

internal delegate Task<bool> SendChatroomMessageHandler(ChatroomSendRequest request, CancellationToken cancellationToken);

internal sealed class ChatroomFlow(
    TiebaOperationDispatcher dispatcher,
    IMessageUserQueries users,
    SendChatroomMessageHandler send)
{
    internal async Task<bool> SendChatroomMessageAsync(long chatroomId, ulong forumId, string text,
        IReadOnlyList<long>? atUserIds = null, int robotCode = -1, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateChatroomId(chatroomId);
        ValidateForumId(forumId);
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Chatroom message text must not be blank.", nameof(text));
        ValidateAtUserIds(atUserIds);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(SendChatroomMessageAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                async (session, ct) =>
                {
                    var account = session.RequireAuthenticatedAccount(nameof(SendChatroomMessageAsync));
                    var selfInfo = await users.GetSelfInfoAsync(ct);
                    var forumLevel = await new GetForumLevel(session.HttpCore).RequestAsync(forumId, ct);
                    var mentions = await ResolveChatroomMentionsAsync(atUserIds, ct);
                    if (string.IsNullOrWhiteSpace(account.SampleId) || string.IsNullOrWhiteSpace(account.ClientId))
                    {
                        var identifiers = await session.ExecuteClientSyncAsync(
                            nameof(SendChatroomMessageAsync),
                            innerCt => new Sync(session.HttpCore).RequestAsync(innerCt),
                            ct);
                        session.UpdateClientIdentifiers(identifiers.ClientId, identifiers.SampleId);
                    }

                    var request = new ChatroomSendRequest(account, selfInfo, forumLevel, chatroomId, forumId,
                        text, mentions, robotCode);
                    return await send(request, ct);
                }),
            cancellationToken);
    }

    private async Task<IReadOnlyList<ChatroomMention>?> ResolveChatroomMentionsAsync(IReadOnlyList<long>? atUserIds,
        CancellationToken cancellationToken)
    {
        if (atUserIds is not { Count: > 0 })
            return null;

        var mentions = new List<ChatroomMention>(atUserIds.Count);
        for (var index = 0; index < atUserIds.Count; index++)
        {
            var userId = atUserIds[index];
            var profile = await LoadMentionProfileAsync(userId, cancellationToken);
            mentions.Add(new ChatroomMention(userId, profile.NickName, profile.Portrait, index));
        }

        return mentions;
    }

    private async Task<UserInfoPf> LoadMentionProfileAsync(long userId, CancellationToken cancellationToken)
    {
        var profile = await users.GetProfileAsync(checked((int)userId), cancellationToken);
        if (!string.IsNullOrWhiteSpace(profile.Portrait) && !string.IsNullOrWhiteSpace(profile.NickName))
            return profile;

        return await users.GetProfileAsync(checked((int)userId), cancellationToken);
    }

    private static void ValidateAtUserIds(IReadOnlyList<long>? atUserIds)
    {
        if (atUserIds is null) return;
        if (atUserIds.Any(static userId => userId <= 0))
            throw new ArgumentOutOfRangeException(nameof(atUserIds), atUserIds,
                "Mentioned user ids must be positive.");
    }

    private static void ValidateForumId(ulong forumId)
    {
        if (forumId == 0)
            throw new ArgumentOutOfRangeException(nameof(forumId), forumId, "Forum id must be positive.");
    }

    private static void ValidateChatroomId(long chatroomId)
    {
        if (chatroomId <= 0)
            throw new ArgumentOutOfRangeException(nameof(chatroomId), chatroomId, "Chatroom id must be positive.");
    }
}
