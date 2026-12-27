using System.Buffers.Binary;
using System.IO.Compression;

namespace AioTieba4DotNet.Transport.Chatrooms;

internal static class ChatroomFrames
{
    internal static async Task WriteAsync(Stream stream, byte[] rpcBody, byte[] lcmBody,
        CancellationToken cancellationToken)
    {
        var header = new byte[12];
        header[0] = (byte)'l';
        header[1] = (byte)'c';
        header[2] = (byte)'p';
        header[3] = 1;
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), rpcBody.Length + lcmBody.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8, 4), rpcBody.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(rpcBody, cancellationToken);
        await stream.WriteAsync(lcmBody, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    internal static async Task<(RpcMeta RpcMeta, byte[] LcmBody)> ReadAsync(Stream stream,
        CancellationToken cancellationToken)
    {
        var prefix = new byte[4];
        await ReadExactAsync(stream, prefix, cancellationToken);
        if (prefix[0] != (byte)'l' || prefix[1] != (byte)'c' || prefix[2] != (byte)'p' || prefix[3] != 1)
            throw new TiebaProtocolException("Invalid BLCP response prefix.");

        var lengths = new byte[8];
        await ReadExactAsync(stream, lengths, cancellationToken);
        var totalLength = BinaryPrimitives.ReadInt32BigEndian(lengths.AsSpan(0, 4));
        var rpcLength = BinaryPrimitives.ReadInt32BigEndian(lengths.AsSpan(4, 4));
        if (totalLength < rpcLength || rpcLength <= 0)
            throw new TiebaProtocolException("Invalid BLCP response lengths.");

        var payload = new byte[totalLength];
        await ReadExactAsync(stream, payload, cancellationToken);
        var rpcBody = payload.AsSpan(0, rpcLength).ToArray();
        var lcmBody = payload.AsSpan(rpcLength).ToArray();
        var rpcMeta = RpcMeta.Parser.ParseFrom(rpcBody);

        if (rpcMeta.CompressType == 1)
            lcmBody = DecompressGzip(lcmBody);

        return (rpcMeta, lcmBody);
    }

    private static async Task ReadExactAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var length = await stream.ReadAsync(buffer.AsMemory(read, buffer.Length - read), cancellationToken);
            if (length == 0)
                throw new EndOfStreamException("BLCP stream closed unexpectedly.");
            read += length;
        }
    }

    private static byte[] DecompressGzip(byte[] payload)
    {
        using var source = new MemoryStream(payload);
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var target = new MemoryStream();
        gzip.CopyTo(target);
        return target.ToArray();
    }
}
