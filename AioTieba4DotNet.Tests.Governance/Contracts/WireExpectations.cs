#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

// 逐项审阅的历史离线样例。这里的上游预期沿用旧输入，不能作为新版上游的实测结果。
internal static class WireExpectations
{
    // 从库的程序集元数据独立核对 User-Agent，保留预发布版本，去掉构建标识。
    private static readonly string LibraryVersion = typeof(TiebaClient).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+', 2)[0]
        ?? throw new InvalidOperationException("Missing library informational version.");

    internal static IReadOnlyList<TransportParityDiff> For(string auditUnit) => auditUnit switch
    {
        // 图片请求保留输入 URL 的查询串，旧预期只取主机和路径。
        "forums.get_images.request" =>
        [
            new("query.keys", "", "timestamp | cursor"),
            new("query.fields", "", "timestamp=<masked:timestamp> | cursor=<masked:cursor>")
        ],
        "forums.sign_forums.request" => WebForm(44),
        "forums.get_self_follow_forums.request" => WebForm(59),
        "forums.get_last_replyers.http-request" => AppProto(125),
        "forums.get_square_forums.http-request" => AppProto(316),
        // 模拟连接失败时，Auto 继续调用 HTTP。
        "forums.get_last_replyers.fallback-path" or "forums.get_square_forums.fallback-path" =>
        [
            new("fallbackTransportPath", "ws.connect", "ws.connect | http.execute")
        ],
        // 两个样例在请求工厂返回前失败，.NET 归一化异常时尚未取得 URI。
        "transport.http.error-normalization.transport" =>
        [
            new("errorNormalization.exceptionType", "HTTPStatusError", "TiebaTransportException"),
            new("errorNormalization.message", "(0, network down)", "HTTP WebGet request to '<unknown-uri>' failed.")
        ],
        "transport.http.error-normalization.timeout" =>
        [
            new("errorNormalization.exceptionType", "aiohttp.ServerTimeoutError", "TiebaTimeoutException"),
            new("errorNormalization.message", "Connection timeout to host http://example.com",
                "HTTP WebGet request to '<unknown-uri>' timed out.")
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(auditUnit), auditUnit, "Unreviewed wire audit unit.")
    };

    // 内存处理器看到表单长度和显式请求头，未附加旧样例中的默认头和模拟 Cookie。
    private static TransportParityDiff[] WebForm(int length) =>
    [
        new("headers",
            "Accept-Encoding: gzip, deflate | Cache-Control: no-cache | Connection: keep-alive | " +
            $"Content-Type: application/x-www-form-urlencoded | Subapp-Type: hybrid | User-Agent: aiotieba/{LibraryVersion}",
            $"Content-Length: {length} | Content-Type: application/x-www-form-urlencoded | Subapp-Type: hybrid"),
        new("cookies", $"BDUSS={new string('b', 192)} | STOKEN={new string('s', 64)}", "")
    ];

    // 旧样例未列出 multipart 封装带来的长度和边界。
    private static TransportParityDiff[] AppProto(int length) =>
    [
        new("headers",
            "Accept-Encoding: gzip | Connection: keep-alive | Host: tiebac.baidu.com | " +
            $"User-Agent: aiotieba/{LibraryVersion} | x_bd_data_type: protobuf",
            $"Accept-Encoding: gzip | Connection: keep-alive | Content-Length: {length} | " +
            "Content-Type: multipart/form-data; boundary=-*_r1999 | Host: tiebac.baidu.com | " +
            $"User-Agent: aiotieba/{LibraryVersion} | x_bd_data_type: protobuf")
    ];
}
