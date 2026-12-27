using AioTieba4DotNet.Internal;

namespace AioTieba4DotNet;

/// <summary>
///     提供当前贴吧客户端库的版本信息。
/// </summary>
public static class VersionInfo
{
    /// <summary>
    ///     获取库的版本号。
    /// </summary>
    /// <value>程序集信息版本中第一个 <c>+</c> 之前的部分。没有 <c>+</c> 时保留完整版本。</value>
    public static string Version => Const.Version;
}
