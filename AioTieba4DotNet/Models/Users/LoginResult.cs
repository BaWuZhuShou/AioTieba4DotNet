using AioTieba4DotNet.Models.Shared;

namespace AioTieba4DotNet.Models.Users;

/// <summary>
///     包含登录接口返回的用户信息和会话 TBS。
/// </summary>
public sealed class LoginResult
{
    /// <summary>
    ///     获取本次登录的用户信息。
    /// </summary>
    public required UserInfo User { get; init; }

    /// <summary>
    ///     获取登录接口返回的 TBS。
    /// </summary>
    public string Tbs { get; init; } = string.Empty;
}
