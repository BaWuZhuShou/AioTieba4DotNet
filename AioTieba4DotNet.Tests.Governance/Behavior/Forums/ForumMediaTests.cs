#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Tests.Governance.Contracts;
using AioTieba4DotNet.Tests.Governance.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

[TestClass]
public sealed class ForumMediaTests
{
    [TestMethod]
    public async Task RelativeImageUrlIsRejectedBeforeIo()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();

        var ex = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => client.Forums.GetImageBytesAsync("relative.jpg"));

        Assert.AreEqual("imageUrl", ex.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow("file:///tmp/image.png")]
    [DataRow("   ")]
    public async Task InvalidImageUrlsFaultBothTasksBeforeIo(string url)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();

        var bytes = client.Forums.GetImageBytesAsync(url);
        var image = client.Forums.GetImageAsync(url);

        Assert.AreEqual("imageUrl", (await Assert.ThrowsExactlyAsync<ArgumentException>(() => bytes)).ParamName);
        Assert.AreEqual("imageUrl", (await Assert.ThrowsExactlyAsync<ArgumentException>(() => image)).ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task RequiredTextValidationPrecedesUnsupportedSize()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        const ForumImageSize size = (ForumImageSize)99;

        var hash = client.Forums.GetImageByHashAsync(" ", size);
        var portrait = client.Forums.GetPortraitAsync("", size);

        Assert.AreEqual("rawHash", (await Assert.ThrowsExactlyAsync<ArgumentException>(() => hash)).ParamName);
        Assert.AreEqual("portrait", (await Assert.ThrowsExactlyAsync<ArgumentException>(() => portrait)).ParamName);
        Assert.IsTrue((await client.Forums.GetImageByHashAsync("hash", size)).IsEmpty);
        Assert.IsTrue((await client.Forums.GetPortraitAsync("portrait", size)).IsEmpty);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task CancellationPrecedesMediaValidation()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var token = new CancellationToken(true);

        Task[] operations =
        [
            client.Forums.GetImageBytesAsync("", token),
            client.Forums.GetImageAsync("", token),
            client.Forums.GetImageByHashAsync("", cancellationToken: token),
            client.Forums.GetPortraitAsync("", cancellationToken: token)
        ];
        foreach (var operation in operations)
        {
            var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => operation);
            Assert.AreEqual(token, error.CancellationToken);
        }

        transport.AssertComplete();
    }

    [TestMethod]
    public async Task HttpBytesRetainRawContentAndHttpsImageIncludesMetadata()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        var raw = HttpRequestAddress.Create("images.example", "/bytes.png", "version=1");
        var image = new Uri("https://images.example/photo.png");
        ExpectPng(transport, raw);
        ExpectPng(transport, image);

        var bytes = await client.Forums.GetImageBytesAsync(raw.AbsoluteUri);
        var result = await client.Forums.GetImageAsync(image.AbsoluteUri);

        CollectionAssert.AreEqual(PngHeader(), bytes.Data);
        Assert.AreEqual(ForumImageFormat.Png, result.Format);
        Assert.AreEqual(3, result.Width);
        Assert.AreEqual(2, result.Height);
        transport.AssertComplete("/bytes.png", "/photo.png");
    }

    [TestMethod]
    [DataRow(ForumImageSize.Small, "/forum/w=720;q=60;g=0/sign=__/abc.jpg", "/sys/portraitn/item/user")]
    [DataRow(ForumImageSize.Medium, "/forum/w=960;q=60;g=0/sign=__/abc.jpg", "/sys/portrait/item/user")]
    [DataRow(ForumImageSize.Large, "/forum/pic/item/abc.jpg", "/sys/portraith/item/user")]
    public async Task SizeSelectsHashAndPortraitUrls(ForumImageSize size, string hashPath, string portraitPath)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        ExpectPng(transport, HttpRequestAddress.Create("imgsrc.baidu.com", hashPath));
        ExpectPng(transport, HttpRequestAddress.Create("tb.himg.baidu.com", portraitPath));

        var image = await client.Forums.GetImageByHashAsync("abc", size);
        var portrait = await client.Forums.GetPortraitAsync("user", size);

        Assert.AreEqual(3, image.Width);
        Assert.AreEqual(2, portrait.Height);
        transport.AssertComplete(hashPath, portraitPath);
    }

    [TestMethod]
    public async Task HttpFailurePreservesTransportError()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();
        transport.Expect("/missing", (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));

        var error = await Assert.ThrowsExactlyAsync<TiebaTransportException>(
            () => client.Forums.GetImageAsync("https://images.example/missing"));

        Assert.Contains("404", error.Message);
        transport.AssertComplete("/missing");
    }

    private static byte[] PngHeader() =>
    [
        137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82,
        0, 0, 0, 3, 0, 0, 0, 2
    ];

    private static void ExpectPng(ForumLookupTestTransport transport, Uri expected)
    {
        transport.Expect(expected.AbsolutePath, (request, _) =>
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual(expected.AbsoluteUri, request.RequestUri!.AbsoluteUri);
            Assert.AreEqual("tieba.baidu.com", request.Headers.GetValues("Referer").Single());
            Assert.AreEqual("gzip, deflate", request.Headers.AcceptEncoding.ToString());
            Assert.IsTrue(request.Headers.CacheControl!.NoCache);
            Assert.IsTrue(request.Headers.Connection.Contains("keep-alive"));
            Assert.StartsWith("aiotieba/", request.Headers.UserAgent.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(PngHeader())
                {
                    Headers = { ContentType = new MediaTypeHeaderValue("image/png") }
                }
            });
        });
    }
}
