namespace AioTieba4DotNet.Contracts;

/// <summary>
///     保存贴吧账号的登录凭据。
/// </summary>
public sealed class Account
{
    /// <summary>
    ///     使用指定的登录凭据创建账号。
    /// </summary>
    /// <param name="bduss">账号的 BDUSS，默认为空字符串。</param>
    /// <param name="stoken">账号的 STOKEN，默认为空字符串。</param>
    public Account(string bduss = "", string stoken = "")
    {
        Bduss = bduss;
        Stoken = stoken;
    }

    /// <summary>
    ///     获取账号的 BDUSS 凭据。
    /// </summary>
    public string Bduss { get; init; }

    /// <summary>
    ///     获取账号的 STOKEN 凭据。
    /// </summary>
    public string Stoken { get; init; }

    /// <summary>
    ///     使用当前账号的凭据创建客户端配置。
    /// </summary>
    /// <returns>包含当前 BDUSS 和 STOKEN 的新配置。</returns>
    public TiebaOptions ToTiebaOptions()
    {
        return new TiebaOptions { Bduss = Bduss, Stoken = Stoken };
    }
}
