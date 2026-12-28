#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Internal;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class HttpParityHandlerTests
{
    private static readonly string Bduss = new('b', 192);
    private static readonly string Stoken = new('s', 64);

    [TestMethod]
    public async Task ExplicitCookieWinsAndImageRefererIsNormalized()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://imgsrc.baidu.com/sample");
        TiebaHttpRequestMetadata.Apply(request, TiebaHttpRequestKind.WebGet, new Account(Bduss, Stoken));
        request.Headers.Add("Cookie", "preset=1");
        request.Headers.Referrer = new Uri("https://tieba.baidu.com/p/42");

        await InspectAsync(request, sent =>
        {
            var cookie = sent.Headers.GetValues("Cookie").Single();
            var imageReferer = sent.Headers.GetValues("Referer").Single();
            Assert.AreEqual("preset=1", cookie);
            Assert.AreEqual("tieba.baidu.com", imageReferer);
        });
    }

    [TestMethod]
    public async Task WebCookiesUseOnlyPresentAccountFieldsAndRespectAnExplicitHeader()
    {
        (Account? Account, string? Preset, string? Expected)[] cases =
        [
            (null, null, null),
            (new Account(), null, null),
            (new Account(Bduss), null, $"BDUSS={Bduss}"),
            (new Account(stoken: Stoken), null, $"STOKEN={Stoken}"),
            (new Account(new string(' ', 192), Stoken), null, $"STOKEN={Stoken}"),
            (new Account(Bduss, new string(' ', 64)), null, $"BDUSS={Bduss}"),
            (new Account(Bduss, Stoken), null, $"BDUSS={Bduss}; STOKEN={Stoken}"),
            (new Account(Bduss, Stoken), "preset=1", "preset=1")
        ];
        foreach (var (account, preset, expected) in cases)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://tieba.baidu.com/form");
            TiebaHttpRequestMetadata.Apply(request, TiebaHttpRequestKind.WebForm, account);
            if (preset != null) request.Headers.Add("Cookie", preset);

            await InspectAsync(request, sent =>
            {
                var actual = sent.Headers.TryGetValues("Cookie", out var values) ? values.Single() : null;
                Assert.AreEqual(expected, actual);
            });
        }
    }

    [TestMethod]
    [DataRow("https://himg.baidu.com/portrait", "https://tieba.baidu.com/p/42", "tieba.baidu.com")]
    [DataRow("https://imgsrc.baidu.com/image", "https://other.invalid/p/42", "https://other.invalid/p/42")]
    [DataRow("https://imgsrc.baidu.com/image", "https://[bad", "https://[bad")]
    [DataRow("https://imgsrc.baidu.com/image", null, null)]
    [DataRow("https://tieba.baidu.com/page", "https://tieba.baidu.com/p/42", "https://tieba.baidu.com/p/42")]
    public async Task InferredWebRequestNormalizesOnlyImageReferersFromTieba(
        string target, string? referer, string? expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, target);
        if (referer != null) request.Headers.TryAddWithoutValidation("Referer", referer);

        await InspectAsync(request, sent =>
        {
            var actual = sent.Headers.TryGetValues("Referer", out var values) ? values.Single() : null;
            Assert.AreEqual(expected, actual);
            AssertWebHeaders(sent);
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task InferredAppRequestClearsAcceptOnlyForMultipartContent(bool multipart)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://tiebac.baidu.com/app")
        {
            Content = multipart ? new MultipartFormDataContent() : new FormUrlEncodedContent([])
        };
        request.Headers.Accept.ParseAdd("text/plain");
        request.Headers.UserAgent.ParseAdd("fixture/1");
        request.Headers.AcceptEncoding.ParseAdd("br");
        request.Headers.Connection.Add("close");
        request.Headers.Host = "fixture.invalid";

        await InspectAsync(request, sent =>
        {
            AssertAppHeaders(sent);
            Assert.AreEqual(multipart ? "" : "text/plain", sent.Headers.Accept.ToString());
        });
    }

    [TestMethod]
    public async Task InferredWebPostReplacesTransportHeadersAndKeepsAccept()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://tieba.baidu.com/page");
        request.Headers.UserAgent.ParseAdd("fixture/1");
        request.Headers.AcceptEncoding.ParseAdd("br");
        request.Headers.Connection.Add("close");
        request.Headers.Add("Cache-Control", "private");
        request.Headers.Accept.ParseAdd("text/plain");

        await InspectAsync(request, sent =>
        {
            AssertWebHeaders(sent);
            Assert.AreEqual("text/plain", sent.Headers.Accept.ToString());
        });
    }

    [TestMethod]
    public async Task ExplicitAppKindOverridesWebHostAndClearsAcceptOnlyForProto()
    {
        foreach (var kind in new[] { TiebaHttpRequestKind.AppForm, TiebaHttpRequestKind.AppProto })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://tieba.baidu.com/app");
            request.Headers.Accept.ParseAdd("text/plain");
            TiebaHttpRequestMetadata.Apply(request, kind, new Account(Bduss, Stoken));

            await InspectAsync(request, sent =>
            {
                AssertAppHeaders(sent);
                Assert.AreEqual(kind == TiebaHttpRequestKind.AppProto ? "" : "text/plain", sent.Headers.Accept.ToString());
                Assert.IsFalse(sent.Headers.Contains("Cookie"));
            });
        }
    }

    [TestMethod]
    public async Task CustomKindUsesAppOrWebHostAndRestrictsAccountCookiesToTheWebHost()
    {
        var account = new Account(Bduss, Stoken);
        using var app = new HttpRequestMessage(HttpMethod.Post, "https://tiebac.baidu.com/custom");
        TiebaHttpRequestMetadata.Apply(app, TiebaHttpRequestKind.Custom, account);
        await InspectAsync(app, sent =>
        {
            AssertAppHeaders(sent);
            Assert.IsFalse(sent.Headers.Contains("Cookie"));
        });

        using var web = new HttpRequestMessage(HttpMethod.Get, "https://tieba.baidu.com/custom");
        TiebaHttpRequestMetadata.Apply(web, TiebaHttpRequestKind.Custom, account);
        await InspectAsync(web, sent =>
        {
            AssertWebHeaders(sent);
            Assert.AreEqual($"BDUSS={Bduss}; STOKEN={Stoken}", sent.Headers.GetValues("Cookie").Single());
        });

        using var image = new HttpRequestMessage(HttpMethod.Get, "https://imgsrc.baidu.com/custom");
        image.Headers.Referrer = new Uri("https://tieba.baidu.com/p/42");
        TiebaHttpRequestMetadata.Apply(image, TiebaHttpRequestKind.Custom, account);
        await InspectAsync(image, sent =>
        {
            AssertWebHeaders(sent);
            Assert.IsFalse(sent.Headers.Contains("Cookie"));
            Assert.AreEqual("tieba.baidu.com", sent.Headers.GetValues("Referer").Single());
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UnknownHostPreservesCallerHeaders(bool explicitCustom)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://tieba.baidu.com.fixture.invalid/page");
        if (explicitCustom) TiebaHttpRequestMetadata.Apply(request, TiebaHttpRequestKind.Custom, new Account(Bduss, Stoken));
        request.Headers.UserAgent.ParseAdd("fixture/1");
        request.Headers.AcceptEncoding.ParseAdd("br");
        await InspectAsync(request, sent =>
        {
            Assert.AreEqual("fixture/1", sent.Headers.UserAgent.ToString());
            Assert.AreEqual("br", sent.Headers.AcceptEncoding.ToString());
            Assert.IsFalse(sent.Headers.Contains("Cookie"));
        });
    }

    [TestMethod]
    public async Task ExplicitWebKindOnThirdPartyHostDoesNotSendAccountCookies()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://tieba.baidu.com.fixture.invalid/page");
        TiebaHttpRequestMetadata.Apply(request, TiebaHttpRequestKind.WebGet, new Account(Bduss, Stoken));
        await InspectAsync(request, sent =>
        {
            AssertWebHeaders(sent);
            Assert.IsFalse(sent.Headers.Contains("Cookie"));
        });
    }

    [TestMethod]
    public async Task MissingUriLeavesExplicitWebRequestUntouched()
    {
        using var request = new HttpRequestMessage();
        request.Headers.UserAgent.ParseAdd("fixture/1");
        TiebaHttpRequestMetadata.Apply(request, TiebaHttpRequestKind.WebGet, new Account(Bduss, Stoken));
        await InspectAsync(request, sent =>
        {
            Assert.IsNull(sent.RequestUri);
            Assert.AreEqual("fixture/1", sent.Headers.UserAgent.ToString());
            Assert.IsFalse(sent.Headers.Contains("Cookie"));
        });
    }

    private static void AssertAppHeaders(HttpRequestMessage sent)
    {
        Assert.AreEqual($"aiotieba/{Const.Version}", sent.Headers.UserAgent.ToString());
        Assert.AreEqual("tiebac.baidu.com", sent.Headers.Host);
        Assert.AreEqual("gzip", sent.Headers.AcceptEncoding.ToString());
        Assert.AreEqual("keep-alive", sent.Headers.Connection.ToString());
    }

    private static void AssertWebHeaders(HttpRequestMessage sent)
    {
        Assert.AreEqual($"aiotieba/{Const.Version}", sent.Headers.UserAgent.ToString());
        Assert.AreEqual("gzip, deflate", sent.Headers.AcceptEncoding.ToString());
        Assert.AreEqual("no-cache", sent.Headers.CacheControl?.ToString());
        Assert.AreEqual("keep-alive", sent.Headers.Connection.ToString());
    }

    private static async Task InspectAsync(HttpRequestMessage request, Action<HttpRequestMessage> inspect)
    {
        var handler = new ControlledHttpHandler((sent, _) =>
        {
            inspect(sent);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var invoker = new HttpMessageInvoker(new TiebaHttpParityHandler(handler));
        using var response = await invoker.SendAsync(request, CancellationToken.None);
        Assert.AreEqual(1, handler.SendCount);
    }
}
