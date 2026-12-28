#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Text;
using AioTieba4DotNet.Internal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Client;

[TestClass]
public sealed class InternalUtilityTests
{
    [TestMethod]
    public void ForumCountsPreservePlainIntegersAndScaleTenThousandsBeforeTruncation()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.AreEqual(17, Utils.TbNumToInt("17"));
            Assert.AreEqual(12345, Utils.TbNumToInt("1.23456万"));
            Assert.ThrowsExactly<FormatException>(() => Utils.TbNumToInt("unknown万"));
            Assert.ThrowsExactly<FormatException>(() => Utils.TbNumToInt(""));
            Assert.ThrowsExactly<ArgumentNullException>(() => Utils.TbNumToInt(null!));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void GeneratedAndroidIdHasSixteenLowercaseHexDigits()
    {
        var androidId = Utils.GenerateAndroidId();
        Assert.HasCount(16, androidId);
        Assert.IsTrue(androidId.All(char.IsAsciiHexDigitLower));
    }

    [TestMethod]
    [DataRow("", "04040404")]
    [DataRow("616263", "61626301")]
    [DataRow("61626364", "6162636404040404")]
    public void PaddingAddsAndRemovesCompleteOrPartialBlocks(string dataHex, string paddedHex)
    {
        var data = Convert.FromHexString(dataHex);
        var padded = Convert.FromHexString(paddedHex);
        CollectionAssert.AreEqual(padded, Utils.ApplyPkcs7Padding(data, 4));
        CollectionAssert.AreEqual(data, Utils.RemovePkcs7Padding(padded, 4));
    }

    [TestMethod]
    [DataRow("", "The data cannot be empty")]
    [DataRow("01020300", "Invalid padding size")]
    [DataRow("0102030405", "Invalid padding size")]
    [DataRow("0103", "Padding size is greater than the length of the data")]
    public void RemovingPaddingRejectsInvalidSizes(string paddedHex, string reason)
    {
        var padded = Convert.FromHexString(paddedHex);
        var error = Assert.ThrowsExactly<ArgumentException>(() => Utils.RemovePkcs7Padding(padded, 4));
        Assert.AreEqual("paddedData", error.ParamName);
        Assert.StartsWith(reason, error.Message);
    }

    [TestMethod]
    public void Rc4RejectsMissingKeyAndData()
    {
        Assert.AreEqual("key", Assert.ThrowsExactly<ArgumentNullException>(() => new Rc4(null!)).ParamName);
        Assert.AreEqual("key", Assert.ThrowsExactly<ArgumentException>(() => new Rc4([])).ParamName);
        var cipher = new Rc4("fixture-rc4-key!"u8.ToArray());
        Assert.AreEqual("data", Assert.ThrowsExactly<ArgumentNullException>(() => cipher.Crypt(null!)).ParamName);
    }

    [TestMethod]
    public void Rc4MatchesFixedProtocolBytesInBothDirections()
    {
        // 固定合成样本由 OpenSSL RC4 输出按协议异或 42 得到。
        var key = "fixture-rc4-key!"u8.ToArray();
        var data = "fixture payload"u8.ToArray();
        var encoded = Convert.FromHexString("A2EBDB7B6A2D0B524CDB61B528BB8D");
        var sender = new Rc4(key);
        Assert.IsEmpty(sender.Crypt([]));
        CollectionAssert.AreEqual(encoded, sender.Crypt(data));
        CollectionAssert.AreEqual(data, new Rc4(key).Crypt(encoded));
    }

    [TestMethod]
    [DataRow("0123456789abcdeé", "01234567-89ab-cdef-0123-456789abcdef", "android_id. Expected 16, got 17")]
    [DataRow("0123456789abcdef", "01234567-89ab-cdef-0123-456789abcdeé", "uuid. Expected 36, got 37")]
    public void DeviceIdentifierValidationCountsUtf8Bytes(string androidId, string uuid, string reason)
    {
        var error = Assert.ThrowsExactly<ArgumentException>(() => TbCrypto.C3Aid(androidId, uuid));
        Assert.Contains(reason, error.Message);
    }

    [TestMethod]
    [DataRow("", "", 0)]
    [DataRow("f", "MY", 8)]
    [DataRow("fo", "MZXQ", 8)]
    [DataRow("foo", "MZXW6", 8)]
    [DataRow("foob", "MZXW6YQ", 8)]
    [DataRow("fooba", "MZXW6YTB", 8)]
    [DataRow("foobar", "MZXW6YTBOI", 16)]
    public void Base32EncodesStandardTextAndReservesWholeGroups(string input, string encoded, int paddedLength)
    {
        ReadOnlySpan<byte> bytes = Encoding.ASCII.GetBytes(input);
        Assert.AreEqual(encoded, TbCrypto.Base32Encode(bytes));
        Assert.AreEqual(paddedLength, Const.BASE32_LEN(bytes.Length));
    }
}
