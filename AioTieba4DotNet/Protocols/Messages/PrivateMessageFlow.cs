using AioTieba4DotNet.Api.GetGroupMsg;
using AioTieba4DotNet.Api.InitWebSocket;
using AioTieba4DotNet.Api.SendMsg;
using AioTieba4DotNet.Api.SetMsgReaded;
using AioTieba4DotNet.Models.Messages;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Protocols;

internal sealed class PrivateMessageFlow(TiebaOperationDispatcher dispatcher, MessageCursorStore cursors)
{
    internal async Task<WsMsgGroups> GetGroupMessagesAsync(int getType, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateGetType(getType);

        await EnsureCursorStoreInitializedAsync(cancellationToken);
        var groupIds = cursors.GetKnownGroupIds();
        if (groupIds.Count == 0)
            return new WsMsgGroups([]);

        return await GetGroupMessagesCoreAsync(groupIds, getType, cancellationToken);
    }

    internal async Task<WsMsgGroups> GetGroupMessagesAsync(IReadOnlyList<long> groupIds, int getType,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateGroupIds(groupIds);
        ValidateGetType(getType);

        await EnsureCursorStoreInitializedAsync(cancellationToken);
        return await GetGroupMessagesCoreAsync(groupIds, getType, cancellationToken);
    }

    internal async Task<long> SendMessageAsync(long userId, string content, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateUserId(userId);
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException("Message content must not be blank.", nameof(content));

        await EnsureCursorStoreInitializedAsync(cancellationToken);

        var messageId = await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<long>(
                nameof(SendMessageAsync),
                TiebaOperationCapabilities.WebSocketOnly(true),
                ExecuteWebSocketAsync: (session, ct) =>
                    new SendMsg(session.WsCore).RequestAsync(userId, content, cursors.GetRecordId(), ct)),
            cancellationToken);

        cursors.Update(cursors.PrivateGroupId, messageId);

        return messageId;
    }

    internal async Task<bool> SetMessageReadAsync(WsMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(message);
        if (message.GroupTypeValue != GroupType.PrivateMessage)
            throw new TiebaProtocolException("Only private-message websocket items can be marked as read.");

        ValidateUserId(message.User.UserId);
        ValidateMessageId(message.MsgId);

        await EnsureCursorStoreInitializedAsync(cancellationToken);

        var groupId = cursors.PrivateGroupId;
        if (groupId <= 0)
            throw new TiebaProtocolException(
                "Unable to determine the private-message group id for read-state updates.");

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<bool>(
                nameof(SetMessageReadAsync),
                TiebaOperationCapabilities.WebSocketOnly(true),
                ExecuteWebSocketAsync: (session, ct) =>
                    new SetMsgReaded(session.WsCore).RequestAsync(message.User.UserId, groupId, message.MsgId, ct)),
            cancellationToken);
    }

    private async Task EnsureCursorStoreInitializedAsync(CancellationToken cancellationToken)
    {
        await cursors.EnsureInitializedAsync(
            async ct => await dispatcher.ExecuteAsync(
                new TiebaOperationDescriptor<IReadOnlyList<WsMsgGroupInfo>>(
                    "InitWebSocketAsync",
                    TiebaOperationCapabilities.WebSocketOnly(true),
                    ExecuteWebSocketAsync: (session, innerCt) =>
                        new InitWebSocket(session.WsCore).RequestAsync(innerCt)),
                ct),
            cancellationToken);
    }

    private async Task<WsMsgGroups> GetGroupMessagesCoreAsync(IReadOnlyList<long> groupIds, int getType,
        CancellationToken cancellationToken)
    {
        var lastMessageIds = groupIds.Select(cursors.GetLastMessageId).ToList();
        var groups = await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<WsMsgGroups>(
                nameof(GetGroupMessagesAsync),
                TiebaOperationCapabilities.WebSocketOnly(true),
                ExecuteWebSocketAsync: (session, ct) =>
                    new GetGroupMsg(session.WsCore).RequestAsync(groupIds, lastMessageIds, getType, ct)),
            cancellationToken);

        cursors.Update(groups);
        return groups;
    }

    private static void ValidateUserId(long userId)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId), userId, "User id must be positive.");
    }

    private static void ValidateGroupIds(IReadOnlyList<long> groupIds)
    {
        ArgumentNullException.ThrowIfNull(groupIds);
        if (groupIds.Count == 0)
            throw new ArgumentException("At least one group id is required.", nameof(groupIds));

        if (groupIds.Any(static groupId => groupId <= 0))
            throw new ArgumentOutOfRangeException(nameof(groupIds), groupIds, "Group ids must be positive.");
    }

    private static void ValidateGetType(int getType)
    {
        if (getType <= 0)
            throw new ArgumentOutOfRangeException(nameof(getType), getType, "Get type must be positive.");
    }

    private static void ValidateMessageId(long messageId)
    {
        if (messageId <= 0)
            throw new ArgumentOutOfRangeException(nameof(messageId), messageId, "Message id must be positive.");
    }
}
