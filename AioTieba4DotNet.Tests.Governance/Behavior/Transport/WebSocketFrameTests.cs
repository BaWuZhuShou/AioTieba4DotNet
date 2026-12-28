#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.WebSockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class WebSocketFrameTests
{
    [TestMethod]
    public void PlainHeaderPreservesNetworkByteOrderWithOrWithoutAccount()
    {
        var wire = Convert.FromHexString("080102030405060708FF00");
        var codec = new TiebaWebSocketFrameCodec();
        CollectionAssert.AreEqual(wire, codec.Pack([255, 0], 0x01020304, 0x05060708, null));
        using var core = new WebsocketCore();
        CollectionAssert.AreEqual(wire, core.PackWsBytes([255, 0], 0x01020304, 0x05060708, encrypt: false));

        var (payload, command, id) = core.ParseWsBytes(wire);
        Assert.AreEqual(0x01020304, command);
        Assert.AreEqual(0x05060708, id);
        CollectionAssert.AreEqual(new byte[] { 255, 0 }, payload);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CompressedPayloadIsInflatedAfterOptionalDecryption(bool encrypt)
    {
        // 独立 gzip 样本，明文为 UTF-8 的 response。
        var compressed = Convert.FromHexString("1F8B08000000000002FF2B4A2D2EC8CF2B4E0500FB0B7B3E08000000");
        using var core = new WebsocketCore();
        var frame = core.PackWsBytes(compressed, 42, 91, encrypt);
        Assert.AreEqual(encrypt ? 0x88 : 0x08, frame[0]);
        frame[0] |= 0x40;
        var (payload, command, id) = core.ParseWsBytes(frame);
        Assert.AreEqual(42, command);
        Assert.AreEqual(91, id);
        CollectionAssert.AreEqual("response"u8.ToArray(), payload);
    }

    [TestMethod]
    public void EncryptedFrameRemainsOpaqueWithoutAccount()
    {
        var frame = new byte[] { 0x88, 0, 0, 0, 42, 0, 0, 0, 91, 17, 18 };
        var codec = new TiebaWebSocketFrameCodec();
        var (payload, command, id) = codec.Parse(frame, null);
        Assert.AreEqual(42, command);
        Assert.AreEqual(91, id);
        CollectionAssert.AreEqual(new byte[] { 17, 18 }, payload);
        Assert.Throws<CryptographicException>(() => codec.Parse(frame, new Account()));
    }

    [TestMethod]
    public void HeaderOnlyFrameIsValidButShortHeaderAndInvalidGzipAreRejected()
    {
        var codec = new TiebaWebSocketFrameCodec();
        var empty = new byte[] { 0x08, 0, 0, 0, 42, 0, 0, 0, 91 };
        Assert.IsEmpty(codec.Parse(empty, null).Data);
        Assert.ThrowsExactly<TiebaProtocolException>(() => codec.Parse(empty[..8], null));
        Assert.ThrowsExactly<InvalidDataException>(() => codec.Parse(
            [0x48, 0, 0, 0, 42, 0, 0, 0, 91, 1, 2, 3, 4], null));
    }
}
