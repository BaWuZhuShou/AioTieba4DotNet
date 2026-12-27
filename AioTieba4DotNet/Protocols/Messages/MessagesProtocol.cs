using AioTieba4DotNet.Api.GetAts;
using AioTieba4DotNet.Api.GetReplys;
using AioTieba4DotNet.Api.PushNotify;
using AioTieba4DotNet.Models.Messages;
using AioTieba4DotNet.Models.Users;
using AioTieba4DotNet.Transport;
using AioTieba4DotNet.Transport.Chatrooms;

namespace AioTieba4DotNet.Protocols;

internal sealed class MessagesProtocol(
    TiebaOperationDispatcher dispatcher,
    IMessageUserQueries users,
    SendChatroomMessageHandler? sendChatroomMessageAsync = null) : IMessagesProtocol
{
    private readonly PrivateMessageFlow _privateMessages = new(dispatcher, new MessageCursorStore());

    private readonly ChatroomFlow _chatrooms = new(dispatcher, users,
        sendChatroomMessageAsync ?? DefaultSendChatroomMessageAsync);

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

    public Task<bool> SendChatroomMessageAsync(long chatroomId, ulong forumId, string text,
        IReadOnlyList<long>? atUserIds = null, int robotCode = -1, CancellationToken cancellationToken = default)
        => _chatrooms.SendChatroomMessageAsync(chatroomId, forumId, text, atUserIds, robotCode, cancellationToken);

    public Task<bool> SetMessageReadAsync(WsMessage message, CancellationToken cancellationToken = default)
        => _privateMessages.SetMessageReadAsync(message, cancellationToken);

    public IReadOnlyList<WsNotify> ParsePushNotifications(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return PushNotify.ParseBody(payload);
    }

    private static Task<bool> DefaultSendChatroomMessageAsync(ChatroomSendRequest request,
        CancellationToken cancellationToken)
        => new BlcpChatroomSender().SendMessageAsync(request, cancellationToken);

    private static void ValidatePageNumber(int pn)
    {
        if (pn <= 0)
            throw new ArgumentOutOfRangeException(nameof(pn), pn, "Page number must be positive.");
    }

    private static void ValidateRequiredText(string paramName, string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException(message, paramName);
    }
}
