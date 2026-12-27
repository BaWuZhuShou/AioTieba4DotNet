using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Models.Shared;

namespace AioTieba4DotNet.Transport.Chatrooms;

internal sealed class ChatroomSendRequest(
    Account account,
    UserInfo selfInfo,
    ForumLevelInfo forumLevel,
    long chatroomId,
    ulong forumId,
    string text,
    IReadOnlyList<ChatroomMention>? mentions,
    int robotCode)
{
    internal Account Account { get; } = account;
    internal UserInfo SelfInfo { get; } = selfInfo;
    internal ForumLevelInfo ForumLevel { get; } = forumLevel;
    internal long ChatroomId { get; } = chatroomId;
    internal ulong ForumId { get; } = forumId;
    internal string Text { get; } = text;
    internal IReadOnlyList<ChatroomMention>? Mentions { get; } = mentions;
    internal int RobotCode { get; } = robotCode;
}
