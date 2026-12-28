#nullable enable
using System.Collections.Generic;
using System.Threading;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class HttpBoundaryTests
{
    [TestMethod]
    public void NormalizerPreservesTheOriginalTiebaError()
    {
        var original = new TieBaServerException(42, "server rejected request");
        var normalizedTiebaError = TiebaHttpErrorNormalizer.Normalize(original, TiebaHttpRequestKind.WebGet,
            null, timedOut: true, CancellationToken.None);

        Assert.AreSame(original, normalizedTiebaError);
    }

    [TestMethod]
    public void SignReturnsACopyWithTheExpectedSignature()
    {
        List<KeyValuePair<string, string>> fields = [new("q", "a b")];

        var signed = HttpCore.Sign(fields);

        CollectionAssert.AreEqual(new KeyValuePair<string, string>[]
        {
            new("q", "a b"), new("sign", "c446da51be20b375e3b478ee0beea5ae")
        }, signed);
        CollectionAssert.AreEqual(new KeyValuePair<string, string>[] { new("q", "a b") }, fields);
    }
}
