#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Transport;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class HttpRequestFactoryTests
{
    private static readonly Uri Target = new("https://fixture.invalid/resource");

    [TestMethod]
    public async Task AppFormSendsSignedUrlEncodedBody()
    {
        var descriptor = TiebaHttpRequestDescriptor.AppForm(Target, [new("q", "a b")]);
        await AssertSentAsync(descriptor, async sent =>
        {
            Assert.AreEqual(HttpMethod.Post, sent.Method);
            Assert.AreEqual(Target, sent.RequestUri);
            Assert.AreEqual("tiebac.baidu.com", sent.Headers.Host);
            Assert.AreEqual("application/x-www-form-urlencoded", sent.Content!.Headers.ContentType!.MediaType);
            Assert.AreEqual("q=a+b&sign=c446da51be20b375e3b478ee0beea5ae", await sent.Content.ReadAsStringAsync());
        });
    }

    [TestMethod]
    public async Task AppProtoPreservesBinaryBytesInsideItsMultipartEnvelope()
    {
        var descriptor = TiebaHttpRequestDescriptor.AppProto(Target, [0, 255]);
        await AssertSentAsync(descriptor, async sent =>
        {
            Assert.AreEqual(HttpMethod.Post, sent.Method);
            Assert.AreEqual(Target, sent.RequestUri);
            Assert.AreEqual("protobuf", sent.Headers.GetValues("x_bd_data_type").Single());
            Assert.AreEqual("multipart/form-data; boundary=-*_r1999", sent.Content!.Headers.GetValues("Content-Type").Single());
            byte[] expected =
            [
                .. Encoding.ASCII.GetBytes("---*_r1999\r\nContent-Disposition: form-data; name=\"data\"; filename=\"file\"\r\n\r\n"),
                0, 255,
                .. Encoding.ASCII.GetBytes("\r\n---*_r1999--\r\n")
            ];
            CollectionAssert.AreEqual(expected, await sent.Content.ReadAsByteArrayAsync());
        });
    }

    [TestMethod]
    public async Task WebGetSendsFieldsInTheQueryWithoutABody()
    {
        var descriptor = TiebaHttpRequestDescriptor.WebGet(Target, [new("q", "a b"), new("q", "+")], allowRetry: false);
        await AssertSentAsync(descriptor, sent =>
        {
            Assert.AreEqual(HttpMethod.Get, sent.Method);
            Assert.AreEqual("https://fixture.invalid/resource?q=a+b&q=%2B", sent.RequestUri!.AbsoluteUri);
            Assert.IsNull(sent.Content);
            Assert.AreEqual("*/*", sent.Headers.Accept.ToString());
            return Task.CompletedTask;
        });
    }

    [TestMethod]
    public async Task WebFormSendsUnsignedFieldsInTheBody()
    {
        var descriptor = TiebaHttpRequestDescriptor.WebForm(Target, [new("q", "a b"), new("q", "+")]);
        await AssertSentAsync(descriptor, async sent =>
        {
            Assert.AreEqual(HttpMethod.Post, sent.Method);
            Assert.AreEqual(Target, sent.RequestUri);
            Assert.AreEqual("application/x-www-form-urlencoded", sent.Content!.Headers.ContentType!.MediaType);
            Assert.AreEqual("q=a+b&q=%2B", await sent.Content.ReadAsStringAsync());
        });
    }

    private static async Task AssertSentAsync(TiebaHttpRequestDescriptor descriptor, Func<HttpRequestMessage, Task> inspect)
    {
        var handler = new ControlledHttpHandler(async (sent, _) =>
        {
            await inspect(sent);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });
        using var client = new HttpClient(new TiebaHttpParityHandler(handler));
        using var response = await TiebaHttpExecutionPolicy.Default.SendAsync(client, descriptor, account: null);
        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        Assert.AreEqual(1, handler.SendCount);
    }
}
