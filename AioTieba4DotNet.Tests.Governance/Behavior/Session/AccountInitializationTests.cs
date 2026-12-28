#nullable enable
using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Session;

[TestClass]
public sealed class AccountInitializationTests
{
    [TestMethod]
    [DataRow(191, 64, "BDUSS")]
    [DataRow(193, 64, "BDUSS")]
    [DataRow(192, 63, "STOKEN")]
    [DataRow(192, 65, "STOKEN")]
    public void InvalidCredentialLengthsIdentifyRejectedField(int bdussLength, int stokenLength, string field)
    {
        var error = Assert.ThrowsExactly<ArgumentException>(() =>
            new TiebaClient(new string('b', bdussLength), new string('s', stokenLength)));
        Assert.Contains(field, error.Message);
    }

    [TestMethod]
    public async Task ConcurrentCacheMissesUseTheFirstPublishedValue()
    {
        var timeout = TimeSpan.FromSeconds(10);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var secondMiss = new ManualResetEventSlim();
        var account = new Account { Uuid = "fixture" };
        string? cache = null;
        var first = Task.Run(() => account.Initialize(ref cache, owner =>
        {
            entered.SetResult();
            Assert.IsTrue(secondMiss.Wait(timeout));
            return owner.Cuid;
        }));
        await entered.Task.WaitAsync(timeout);

        // 首个工厂持有账户锁，第二个读者已观察到空值，必须在锁内重新检查。
        var second = Task.Run(() =>
        {
            var observed = Volatile.Read(ref cache);
            secondMiss.Set();
            Assert.IsNull(observed);
            return account.Initialize<string>(ref cache, _ =>
                throw new AssertFailedException("The second reader repeated initialization."));
        });
        var values = await Task.WhenAll(first, second).WaitAsync(timeout);
        Assert.AreEqual("baidutiebaappfixture", values[0]);
        Assert.AreSame(values[0], values[1]);
        Assert.AreSame(values[1], cache);
    }

    [TestMethod]
    public void DeviceIdentityIsCachedPerAccountAndSupportsOverrides()
    {
        var account = new Account();
        var cuid = account.Cuid;
        Assert.IsTrue(Guid.TryParseExact(account.Uuid, "D", out _));
        Assert.AreEqual("baidutiebaapp" + account.Uuid, cuid);
        Assert.AreSame(cuid, account.Cuid);
        var androidId = account.AndroidId;
        Assert.HasCount(16, androidId);
        var deviceId = account.CuidGalaxy2;
        Assert.IsFalse(string.IsNullOrWhiteSpace(deviceId));
        Assert.AreSame(androidId, account.AndroidId);
        Assert.AreSame(deviceId, account.CuidGalaxy2);
        var aid = account.C3Aid;
        Assert.IsFalse(string.IsNullOrWhiteSpace(aid));
        Assert.AreSame(aid, account.C3Aid);

        var other = new Account { Uuid = "fixture-uuid" };
        account.Cuid = "fixture-cuid";
        Assert.AreEqual("fixture-cuid", account.Cuid);
        Assert.AreEqual("baidutiebaappfixture-uuid", other.Cuid);
    }

    [TestMethod]
    public void FailedInitializationCanRetryWithUpdatedAccountValue()
    {
        var account = new Account { AndroidId = "invalid" };
        Assert.ThrowsExactly<ArgumentException>(() => _ = account.CuidGalaxy2);
        account.AndroidId = "0123456789abcdef";
        var deviceId = account.CuidGalaxy2;
        Assert.IsFalse(string.IsNullOrWhiteSpace(deviceId));
        Assert.AreSame(deviceId, account.CuidGalaxy2);
    }

    [TestMethod]
    public void AssignedSessionKeyIsUsedByTheCachedCipherOnlyInItsOwnAccount()
    {
        var account = new Account { AesCbcSecKey = "0123456789abcdef"u8.ToArray() };
        var other = new Account();
        using var cipher = account.AesCbcCipher;
        Assert.IsNotNull(cipher);
        Assert.AreSame(cipher, account.AesCbcCipher);
        Assert.AreNotSame(account.AesCbcSecKey, other.AesCbcSecKey);
        using var peer = Aes.Create();
        peer.Key = "0123456789abcdef"u8.ToArray();
        var payload = "fixture-message!"u8.ToArray();
        var encoded = cipher.EncryptCbc(payload, cipher.IV, cipher.Padding);
        CollectionAssert.AreEqual(payload, peer.DecryptCbc(encoded, new byte[16], PaddingMode.None));

        using var webSocket = account.AesEcbCipher;
        using var secondWebSocket = other.AesEcbCipher;
        Assert.AreSame(webSocket, account.AesEcbCipher);
        Assert.AreNotSame(webSocket, secondWebSocket);
        Assert.AreNotSame(account.AesEcbSecKey, other.AesEcbSecKey);
    }
}
