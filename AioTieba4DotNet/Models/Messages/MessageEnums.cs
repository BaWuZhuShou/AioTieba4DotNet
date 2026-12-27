namespace AioTieba4DotNet.Models.Messages;

/// <summary>
///     表示 WebSocket 的连接状态。
/// </summary>
public enum WsStatus
{
    /// <summary>
    ///     连接状态未知。
    /// </summary>
    Unknown = 0,
    /// <summary>
    ///     WebSocket 已断开连接。
    /// </summary>
    Disconnected = 1,
    /// <summary>
    ///     WebSocket 已连接。
    /// </summary>
    Connected = 2
}

/// <summary>
///     表示消息组的类型。
/// </summary>
public enum GroupType
{
    /// <summary>
    ///     消息组类型未知。
    /// </summary>
    Unknown = 0,
    /// <summary>
    ///     私信会话。
    /// </summary>
    PrivateMessage = 1,
    /// <summary>
    ///     聊天室。
    /// </summary>
    Chatroom = 2
}

/// <summary>
///     表示消息的类型。
/// </summary>
public enum MsgType
{
    /// <summary>
    ///     消息类型未知。
    /// </summary>
    Unknown = 0,
    /// <summary>
    ///     文本消息。
    /// </summary>
    Text = 1,
    /// <summary>
    ///     系统消息。
    /// </summary>
    System = 2
}
