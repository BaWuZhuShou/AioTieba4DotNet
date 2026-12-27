namespace AioTieba4DotNet.Contracts;

/// <summary>
///     配置客户端的请求超时和只读 HTTP 请求重试次数。
/// </summary>
public sealed class TimeoutConfig
{
    /// <summary>
    ///     获取单次请求的超时时间。
    /// </summary>
    /// <value>默认为 30 秒。</value>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     获取只读 HTTP 请求的最大重试次数。
    /// </summary>
    /// <value>默认为 0，即不重试。</value>
    public int MaxReadRetryAttempts { get; init; }
}
