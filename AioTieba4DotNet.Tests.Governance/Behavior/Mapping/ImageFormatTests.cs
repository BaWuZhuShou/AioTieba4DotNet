#nullable enable
using System;
using System.Buffers.Binary;
using AioTieba4DotNet.Internal.Mapping;
using AioTieba4DotNet.Models.Forums;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Mapping;

[TestClass]
public sealed class ImageFormatTests
{
    [TestMethod]
    public void TruncatedHeadersAndInvalidDimensionsAreEmpty()
    {
        var png = Png(17, 0x01020304);
        var truncated = ForumImageMapper.ToImage(png[..23], "image/png");
        var valid = ForumImageMapper.ToImage(png, "  image/PnG ");

        Assert.IsTrue(truncated.IsEmpty);
        Assert.IsTrue(new ForumImage { Data = [1], Width = 1, Height = 0 }.IsEmpty);
        Assert.AreEqual(17, valid.Width);
        Assert.AreEqual(0x01020304, valid.Height);
        Assert.AreEqual(ForumImageFormat.Png, valid.Format);
        Assert.AreSame(png, valid.Data);
        Assert.IsFalse(valid.IsEmpty);
        AssertNoImage(Bmp(17, 31)[..25], "image/bmp");
        AssertNoImage([0xFF, 0xD8, 0xFF], "image/jpeg");
    }

    [TestMethod]
    public void CallerSuppliedImagesRequireBothDataAndPositiveDimensions()
    {
        Assert.IsTrue(new ForumImage { Width = 1, Height = 1 }.IsEmpty);
        Assert.IsTrue(new ForumImage { Data = [1], Width = 0, Height = 1 }.IsEmpty);
        Assert.IsTrue(new ForumImage { Data = [1], Width = -1, Height = 1 }.IsEmpty);
        Assert.IsTrue(new ForumImage { Data = [1], Width = 1, Height = -1 }.IsEmpty);
        Assert.IsFalse(new ForumImage { Data = [1], Width = 1, Height = 1 }.IsEmpty);
    }

    [TestMethod]
    [DataRow("IMAGE/PNG")]
    [DataRow(" BmP ")]
    [DataRow("x-JpG")]
    [DataRow("image/JPeG")]
    public void RawBytesDoNotRequireDecodableDimensions(string contentType)
    {
        byte[] data = [0x12, 0x34];
        var bytes = ForumImageMapper.ToBytes(data, contentType);

        Assert.AreSame(data, bytes.Data);
        Assert.IsFalse(bytes.IsEmpty);
        Assert.IsTrue(ForumImageMapper.ToBytes([], contentType).IsEmpty);
        AssertNoImage(data, contentType);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(" ")]
    [DataRow("image/gif")]
    [DataRow("image/png; charset=utf-8")]
    public void UnrecognizedContentTypeRejectsEvenReadableHeaders(string? contentType)
    {
        var png = Png(1, 1);
        var image = Assert.ThrowsExactly<TiebaProtocolException>(() => ForumImageMapper.ToImage(png, contentType));
        var bytes = Assert.ThrowsExactly<TiebaProtocolException>(() => ForumImageMapper.ToBytes(png, contentType));

        Assert.Contains($"'{contentType}'", image.Message);
        Assert.AreEqual(image.Message, bytes.Message);
    }

    [TestMethod]
    public void NullDataIsRejectedBeforeContentType()
    {
        var image = Assert.ThrowsExactly<ArgumentNullException>(() => ForumImageMapper.ToImage(null!, null));
        var bytes = Assert.ThrowsExactly<ArgumentNullException>(() => ForumImageMapper.ToBytes(null!, null));
        Assert.AreEqual("data", image.ParamName);
        Assert.AreEqual("data", bytes.ParamName);
    }

    [TestMethod]
    public void PngRequiresPositiveSignedBigEndianDimensions()
    {
        AssertNoImage(Png(0, 1), "png");
        AssertNoImage(Png(1, 0), "png");
        AssertNoImage(Png(int.MinValue, 1), "png");
        AssertNoImage(Png(1, -1), "png");
        var data = Png(int.MaxValue, 1);
        data[0] = 0; // 现有读取器只取尺寸字段，不验证文件签名。
        var image = ForumImageMapper.ToImage(data, "x-PNG");
        Assert.AreEqual(int.MaxValue, image.Width);
        Assert.AreEqual(1, image.Height);
    }

    [TestMethod]
    [DataRow(31, 31)]
    [DataRow(-31, 31)]
    [DataRow(-2147483647, int.MaxValue)]
    public void BmpUsesNativeByteOrderAndAbsoluteHeight(int height, int expectedHeight)
    {
        var bmp = Bmp(0x01020304, height);
        var image = ForumImageMapper.ToImage(bmp, " image/BmP ");

        Assert.AreEqual(ForumImageFormat.Bmp, image.Format);
        Assert.AreSame(bmp, image.Data);
        Assert.AreEqual(0x01020304, image.Width);
        Assert.AreEqual(expectedHeight, image.Height);
        Assert.IsFalse(image.IsEmpty);
    }

    [TestMethod]
    public void BmpRejectsNonpositiveWidthAndZeroHeight()
    {
        AssertNoImage(Bmp(0, 1), "bmp");
        AssertNoImage(Bmp(-1, -1), "bmp");
        AssertNoImage(Bmp(1, 0), "bmp");
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    public void BmpHeightOverflowPrecedesWidthValidation(int width)
    {
        var data = Bmp(width, int.MinValue);
        Assert.ThrowsExactly<OverflowException>(() => ForumImageMapper.ToImage(data, "bmp"));
        Assert.AreSame(data, ForumImageMapper.ToBytes(data, "bmp").Data);
    }

    [TestMethod]
    [DataRow(0xC0)]
    [DataRow(0xC1)]
    [DataRow(0xC2)]
    [DataRow(0xC3)]
    [DataRow(0xC5)]
    [DataRow(0xC6)]
    [DataRow(0xC7)]
    [DataRow(0xC9)]
    [DataRow(0xCA)]
    [DataRow(0xCB)]
    [DataRow(0xCD)]
    [DataRow(0xCE)]
    [DataRow(0xCF)]
    public void JpegFrameMarkersReadUnsignedBigEndianHeightThenWidth(int marker)
    {
        byte[] data = [0xFF, 0xD8, 0xFF, (byte)marker, 0, 11, 8, 0xFF, 0xFF, 1, 2, 1, 1, 0x11, 0];
        var image = ForumImageMapper.ToImage(data, " image/JpEg ");

        Assert.AreEqual(ForumImageFormat.Jpeg, image.Format);
        Assert.AreSame(data, image.Data);
        Assert.AreEqual(258, image.Width);
        Assert.AreEqual(65535, image.Height);
        Assert.IsFalse(image.IsEmpty);
    }

    [TestMethod]
    [DataRow(0xBF)]
    [DataRow(0xC4)]
    [DataRow(0xC8)]
    [DataRow(0xCC)]
    [DataRow(0xD0)]
    [DataRow(0xE1)]
    public void JpegSkipsOtherSegmentsIncludingEmbeddedFrameMarkers(int marker)
    {
        byte[] data =
        [
            0xFF, 0xD8, 0xFF, (byte)marker, 0, 10, 0xFF, 0xC0, 0, 8, 8, 0, 3, 0,
            0xFF, 0xD8, 0xFF, 0xD9, 1, 2, .. Frame()
        ];

        var image = ForumImageMapper.ToImage(data, "x-JPG");
        Assert.AreEqual(ForumImageFormat.Jpeg, image.Format);
        Assert.AreEqual(17, image.Width);
        Assert.AreEqual(31, image.Height);
    }

    [TestMethod]
    public void JpegRejectsBadStartOrMissingMarkerAndLengthBytes()
    {
        AssertNoImage([0, 0xD8, .. Frame()], "jpg");
        AssertNoImage([0xFF, 0, .. Frame()], "jpg");
        AssertNoImage([0xFF, 0xD8, 0, 0], "jpg");
        byte[] prefix = [0xFF, 0xD8, .. new byte[9]];
        AssertNoImage(prefix, "jpg");
        AssertNoImage([.. prefix, 0xFF], "jpg");
        AssertNoImage([.. prefix, 0xFF, 0xC0], "jpg");
        AssertNoImage([.. prefix, 0xFF, 0xC0, 0], "jpg");
    }

    [TestMethod]
    public void JpegChecksSegmentLengthAndRequiresEightRemainingBytesForFrame()
    {
        AssertNoImage([0xFF, 0xD8, 0xFF, 0xE1, 0, 1, .. Frame()], "jpg");
        AssertNoImage([0xFF, 0xD8, 0xFF, 0xC0, 1, 8, 8, 0, 31, 0, 17, 1], "jpg");
        AssertNoImage([0xFF, 0xD8, .. Frame(9)], "jpg");
        AssertNoImage([0xFF, 0xD8, .. Frame(7)[..^1]], "jpg");
        AssertNoImage([0xFF, 0xD8, .. Frame(width: 0)], "jpg");
        AssertNoImage([0xFF, 0xD8, .. Frame(height: 0)], "jpg");

        // 现有读取器在段长至少为 2 且缓冲区足够时读取尺寸，即使声明长度更短。
        var shortFrame = ForumImageMapper.ToImage([0xFF, 0xD8, .. Frame(2)], "jpg");
        Assert.AreEqual(17, shortFrame.Width);
        Assert.AreEqual(31, shortFrame.Height);
    }

    private static byte[] Frame(byte length = 8, byte width = 17, byte height = 31) =>
        [0xFF, 0xC0, 0, length, 8, 0, height, 0, width, 1];

    private static byte[] Png(int width, int height)
    {
        byte[] data = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, .. new byte[8]];
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), height);
        return data;
    }

    private static byte[] Bmp(int width, int height) =>
        [0x42, 0x4D, .. new byte[16], .. BitConverter.GetBytes(width), .. BitConverter.GetBytes(height)];

    private static void AssertNoImage(byte[] data, string contentType)
    {
        var image = ForumImageMapper.ToImage(data, contentType);
        Assert.IsTrue(image.IsEmpty);
        Assert.IsEmpty(image.Data);
        Assert.AreEqual(ForumImageFormat.Unknown, image.Format);
        Assert.AreEqual(0, image.Width);
        Assert.AreEqual(0, image.Height);
    }
}
