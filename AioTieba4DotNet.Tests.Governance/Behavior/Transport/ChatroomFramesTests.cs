#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Chatrooms;
using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class ChatroomFramesTests
{
    // "lcp"、版本 1、大端总长 4、RPC 长 2、字段 4 的值 7、两个 LCM 字节。
    private static byte[] ExampleFrame => [0x6c, 0x63, 0x70, 1, 0, 0, 0, 4, 0, 0, 0, 2, 0x20, 7, 1, 2];

    [TestMethod]
    public async Task PartialReadsRoundTrip()
    {
        using var output = new MemoryStream();
        var rpc = new RpcMeta { CorrelationId = 7 }.ToByteArray();
        await ChatroomFrames.WriteAsync(output, rpc, new byte[] { 1, 2 }, default);
        CollectionAssert.AreEqual(ExampleFrame, output.ToArray());

        using var fragmented = new FragmentedStream(output.ToArray());
        var frame = await ChatroomFrames.ReadAsync(fragmented, default);
        Assert.AreEqual(7L, frame.RpcMeta.CorrelationId);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, frame.LcmBody);
        Assert.AreEqual(fragmented.Length, fragmented.Position);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task InvalidPrefixStopsBeforeLengths(int index)
    {
        var bytes = ExampleFrame;
        bytes[index] = 0;
        using var input = new MemoryStream(bytes);

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => ChatroomFrames.ReadAsync(input, default));
        Assert.AreEqual(4L, input.Position);
    }

    [TestMethod]
    [DataRow(1, 2)]
    [DataRow(4, 0)]
    [DataRow(4, -1)]
    public async Task InvalidLengthsStopBeforePayload(int totalLength, int rpcLength)
    {
        var bytes = ExampleFrame;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(4), totalLength);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), rpcLength);
        using var input = new MemoryStream(bytes);

        await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => ChatroomFrames.ReadAsync(input, default));
        Assert.AreEqual(12L, input.Position);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(11)]
    [DataRow(15)]
    public async Task TruncationPreservesException(int count)
    {
        using var truncated = new FragmentedStream(ExampleFrame[..count]);
        await Assert.ThrowsExactlyAsync<EndOfStreamException>(() => ChatroomFrames.ReadAsync(truncated, default));
        Assert.AreEqual((long)count, truncated.Position);
    }

    [TestMethod]
    public async Task CanceledReadPreservesCallerToken()
    {
        using var input = new FragmentedStream(ExampleFrame);
        var token = new CancellationToken(canceled: true);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => ChatroomFrames.ReadAsync(input, token));

        Assert.AreEqual(token, error.CancellationToken);
        Assert.AreEqual(0L, input.Position);
    }

    [TestMethod]
    public async Task GzipIsAppliedOnlyToTheLcmBody()
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            gzip.Write(new byte[] { 1, 2 });
        var rpc = new RpcMeta { CorrelationId = 7, CompressType = 1 }.ToByteArray();
        using var output = new MemoryStream();
        await ChatroomFrames.WriteAsync(output, rpc, compressed.ToArray(), default);

        using var input = new FragmentedStream(output.ToArray());
        var frame = await ChatroomFrames.ReadAsync(input, default);
        Assert.AreEqual(1, frame.RpcMeta.CompressType);
        Assert.AreEqual(7L, frame.RpcMeta.CorrelationId);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, frame.LcmBody);
    }

    private sealed class FragmentedStream(byte[] data) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
    }
}
