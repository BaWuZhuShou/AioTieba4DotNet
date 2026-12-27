namespace AioTieba4DotNet.Models.Messages;

/// <summary>
///     表示一个 websocket 消息组。
/// </summary>
public sealed class WsMsgGroup
{
    /// <summary>
    ///     获取消息组 id。
    /// </summary>
    /// <value>A message group id.</value>
    public long GroupId { get; init; }

    /// <summary>
    ///     获取消息组类型。
    /// </summary>
    /// <value>A message group type.</value>
    public int GroupType { get; init; }

    /// <summary>
    ///     获取消息组类型的枚举值。
    /// </summary>
    /// <value>未定义的值映射为 <see cref="AioTieba4DotNet.Models.Messages.GroupType.Unknown" />。原始整数可从 <see cref="GroupType" /> 读取。</value>
    public GroupType GroupTypeValue => Enum.IsDefined(typeof(GroupType), GroupType)
        ? (GroupType)GroupType
        : Models.Messages.GroupType.Unknown;

    /// <summary>
    ///     获取消息列表。
    /// </summary>
    /// <value>A message collection.</value>
    public IReadOnlyList<WsMessage> Messages { get; init; } = [];
}
