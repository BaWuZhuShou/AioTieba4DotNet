using System.Diagnostics.CodeAnalysis;
using AioTieba4DotNet.Api.GetAts;
using AioTieba4DotNet.Api.GetForumLevel;
using AioTieba4DotNet.Api.GetReplys;
using AioTieba4DotNet.Api.PushNotify;
using AioTieba4DotNet.Api.Sync;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Models.Messages;
using AioTieba4DotNet.Models.Shared;
using AioTieba4DotNet.Models.Users;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Chatrooms;

namespace AioTieba4DotNet.Protocols;

[SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
    Justification =
        "The chatroom send delegate preserves the full message-send contract as discrete values so callers can supply protocol fields without a lossy adapter.")]
internal delegate Task<bool> SendChatroomMessageHandler(Account account, UserInfo selfInfo, ForumLevelInfo forumLevel,
    long chatroomId, ulong forumId, string text, IReadOnlyList<ChatroomMention>? mentions, int robotCode,
    CancellationToken cancellationToken);

internal sealed class MessagesProtocol(
    TiebaOperationDispatcher dispatcher,
    IMessageUserQueries users,
    SendChatroomMessageHandler? sendChatroomMessageAsync = null) : IMessagesProtocol
{
    private readonly PrivateMessageFlow _privateMessages = new(dispatcher, new MessageCursorStore());

    private readonly SendChatroomMessageHandler _sendChatroomMessageAsync =
        sendChatroomMessageAsync ?? DefaultSendChatroomMessageAsync;

    public async Task<AtMessages> GetAtsAsync(int pn, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePageNumber(pn);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<AtMessages>(
                nameof(GetAtsAsync),
                TiebaOperationCapabilities.HttpOnly(true),
                (session, ct) => new GetAts(session.HttpCore).RequestAsync(pn, ct)),
            cancellationToken);
    }

    public async Task<ReplyMessages> GetRepliesAsync(int pn, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePageNumber(pn);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<ReplyMessages>(
                nameof(GetRepliesAsync),
                TiebaOperationCapabilities.WebSocketPreferred(true),
                ExecuteHttpAsync: (session, ct) => new GetReplys(session.HttpCore, session.WsCore).RequestHttpAsync(pn, ct),
                ExecuteWebSocketAsync: (session, ct) => new GetReplys(session.HttpCore, session.WsCore).RequestWsAsync(pn, ct)),
            cancellationToken);
    }

    public Task<WsMsgGroups> GetGroupMessagesAsync(int getType, CancellationToken cancellationToken = default)
        => _privateMessages.GetGroupMessagesAsync(getType, cancellationToken);

    public Task<WsMsgGroups> GetGroupMessagesAsync(IReadOnlyList<long> groupIds, int getType,
        CancellationToken cancellationToken = default)
        => _privateMessages.GetGroupMessagesAsync(groupIds, getType, cancellationToken);

    public Task<long> SendMessageAsync(long userId, string content, CancellationToken cancellationToken = default)
        => _privateMessages.SendMessageAsync(userId, content, cancellationToken);

    public async Task<long> SendMessageAsync(string portraitOrUserName, string content,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateRequiredText(nameof(portraitOrUserName), portraitOrUserName,
            "Portrait or user name must not be blank.");

        var user = await users.GetPanelInfoAsync(portraitOrUserName, cancellationToken);
        if (user.UserId <= 0)
            throw new TiebaProtocolException(
                $"Unable to resolve a valid user id from '{portraitOrUserName}' for private messaging.");

        return await SendMessageAsync(user.UserId, content, cancellationToken);
    }

    public async Task<bool> SendChatroomMessageAsync(long chatroomId, ulong forumId, string text,
        IReadOnlyList<long>? atUserIds = null, int robotCode = -1, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateChatroomId(chatroomId);
        ValidateForumId(forumId);
        ValidateRequiredText(nameof(text), text, "Chatroom message text must not be blank.");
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

                    return await _sendChatroomMessageAsync(account, selfInfo, forumLevel, chatroomId, forumId,
                        text, mentions, robotCode, ct);
                }),
            cancellationToken);
    }

    public Task<bool> SetMessageReadAsync(WsMessage message, CancellationToken cancellationToken = default)
        => _privateMessages.SetMessageReadAsync(message, cancellationToken);

    public IReadOnlyList<WsNotify> ParsePushNotifications(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return PushNotify.ParseBody(payload);
    }

    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
        Justification =
            "The default chatroom sender forwards the protocol-shaped message contract directly into the BLCP transport implementation.")]
    private static Task<bool> DefaultSendChatroomMessageAsync(Account account, UserInfo selfInfo,
        ForumLevelInfo forumLevel, long chatroomId, ulong forumId, string text, IReadOnlyList<ChatroomMention>? mentions,
        int robotCode, CancellationToken cancellationToken)
    {
        return new BlcpChatroomSender().SendMessageAsync(account, selfInfo, forumLevel, chatroomId, forumId, text,
            mentions, robotCode, cancellationToken);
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

    private static void ValidatePageNumber(int pn)
    {
        if (pn <= 0)
            throw new ArgumentOutOfRangeException(nameof(pn), pn, "Page number must be positive.");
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

    private static void ValidateRequiredText(string paramName, string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException(message, paramName);
    }
}
