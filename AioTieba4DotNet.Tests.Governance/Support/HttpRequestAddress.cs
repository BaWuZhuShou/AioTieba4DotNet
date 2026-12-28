#nullable enable
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Support;

internal static class HttpRequestAddress
{
    internal static Uri Create(string host, string path, string query = "") =>
        new UriBuilder(Uri.UriSchemeHttp, host, 80, path) { Query = query }.Uri;

    internal static void AssertMatches(Uri? actual, string host, string path, string query = "")
    {
        Assert.IsNotNull(actual);
        var expected = Create(host, path, query);
        // AbsoluteUri 同时保留查询顺序、用户信息和片段。
        Assert.AreEqual(expected.AbsoluteUri, actual.AbsoluteUri);
    }
}
