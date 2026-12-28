#nullable enable
using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Support;

// 只读取 AppProto 单个表单分段中的原始字节，消息类型和业务字段留给调用方核对。
internal static class MultipartProtobuf
{
    internal static async Task<byte[]> ReadAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var content = request.Content;
        Assert.IsNotNull(content);
        var type = content.Headers.ContentType;
        Assert.IsNotNull(type);
        Assert.AreEqual("multipart/form-data", type.MediaType);
        var boundary = type.Parameters.SingleOrDefault(p => p.Name == "boundary")?.Value?.Trim('"');
        Assert.IsFalse(string.IsNullOrWhiteSpace(boundary), "Missing multipart boundary.");

        var body = await content.ReadAsByteArrayAsync(cancellationToken);
        var opening = Encoding.ASCII.GetBytes($"--{boundary}\r\n");
        var closing = Encoding.ASCII.GetBytes($"\r\n--{boundary}--\r\n");
        Assert.IsTrue(body.AsSpan().StartsWith(opening), "Invalid multipart opening boundary.");
        Assert.IsTrue(body.AsSpan().EndsWith(closing), "Invalid multipart closing boundary.");

        var separator = body.AsSpan().IndexOf("\r\n\r\n"u8);
        Assert.IsTrue(separator >= opening.Length, "Missing multipart header separator.");
        var start = separator + 4;
        var end = body.Length - closing.Length;
        Assert.IsTrue(end > start, "Expected a non-empty protobuf payload.");
        return body[start..end];
    }
}
