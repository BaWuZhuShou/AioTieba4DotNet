using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using AioTieba4DotNet.Api.GetBawuPerm;
using AioTieba4DotNet.Api.GetBlocks;
using AioTieba4DotNet.Api.GetUnblockAppeals;
using AioTieba4DotNet.Api.HandleUnblockAppeals;
using AioTieba4DotNet.Api.SetBawuPerm;
using AioTieba4DotNet.Api.Unblock;
using AioTieba4DotNet.Models.Admins;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Transport.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
public sealed class AdminHttpCoreContractTests
{
    [TestMethod]
    public async Task ReadRequestsUseInjectedCore()
    {
        var (permission, permissionFields) = await CaptureAsync(core => new GetBawuPerm(core),
            api => api.RequestAsync(42, "p"), "GET", "/mo/q/getAuthToolPerm");
        Assert.AreEqual(BawuPermType.None, permission.Permissions);
        AssertFields(permissionFields, "forum_id=42", "portrait=p");

        var (blocks, blockFields) = await CaptureAsync(core => new GetBlocks(core),
            api => api.RequestAsync(42, "u", 2), "GET", "/mo/q/bawublock");
        Assert.IsEmpty(blocks);
        AssertFields(blockFields, "fn=-", "fid=42", "word=u", "is_ajax=1", "pn=2");

        var (appeals, appealFields) = await CaptureAsync(core => new GetUnblockAppeals(core),
            api => api.RequestAsync(42, 2, 10), "POST", "/mo/q/getBawuAppealList");
        Assert.IsEmpty(appeals);
        AssertFields(appealFields, "fn=-", "fid=42", "pn=2", "rn=10", "tbs=fixture-tbs");
    }

    [TestMethod]
    public async Task PermissionAndUnblockWritesKeepTheirFields()
    {
        var (permissionSet, permissionFields) = await CaptureAsync(core => new SetBawuPerm(core),
            api => api.RequestAsync(42, "p", BawuPermType.Unblock), "POST", "/mo/q/setAuthToolPerm");
        Assert.IsTrue(permissionSet);
        var form = permissionFields.ToDictionary(field => field.Name, field => field.Value);
        CollectionAssert.AreEquivalent(new[] { "forum_id", "auth_user_portrait", "perm_setting" }, form.Keys.ToArray());
        Assert.AreEqual("42", form["forum_id"]);
        Assert.AreEqual("p", form["auth_user_portrait"]);
        var settings = JArray.Parse(form["perm_setting"]);
        CollectionAssert.AreEqual((int[])[4, 5, 3, 2], settings.Select(item =>
            (int)(item["perm"] ?? throw new AssertFailedException("Missing perm in perm_setting."))).ToArray());
        CollectionAssert.AreEqual((int[])[1, 0, 0, 0], settings.Select(item =>
            (int)(item["switch"] ?? throw new AssertFailedException("Missing switch in perm_setting."))).ToArray());

        var (unblocked, unblockFields) = await CaptureAsync(core => new Unblock(core),
            api => api.RequestAsync(42, 7), "POST", "/mo/q/bawublockclear");
        Assert.IsTrue(unblocked);
        AssertFields(unblockFields, "fn=-", "fid=42", "block_un=-", "block_uid=7", "tbs=fixture-tbs");
    }

    [TestMethod]
    [DataRow(false, "1")]
    [DataRow(true, "2")]
    public async Task AppealStatusPreservesOrder(bool refuse, string status)
    {
        var (handled, fields) = await CaptureAsync(core => new HandleUnblockAppeals(core),
            api => api.RequestAsync(42, [7, 11], refuse), "POST", "/mo/q/multiAppealhandle");
        Assert.IsTrue(handled);
        AssertFields(fields, "fn=-", "fid=42", "appeal_list[0]=7", "appeal_list[1]=11",
            "refuse_reason=_", $"status={status}", "tbs=fixture-tbs");
    }

    [TestMethod]
    public async Task ServerErrorIsPreserved()
    {
        var (error, fields) = await CaptureAsync(core => new GetBlocks(core),
            api => Assert.ThrowsExactlyAsync<TieBaServerException>(() => api.RequestAsync(42, "u", 2)),
            "GET", "/mo/q/bawublock", """{"no":42,"error":"fixture-error"}""");
        Assert.AreEqual(42, error.Code);
        Assert.Contains("fixture-error", error.Message);
        AssertFields(fields, "fn=-", "fid=42", "word=u", "is_ajax=1", "pn=2");
    }

    private static async Task<(TResult, TransportParityField[])> CaptureAsync<TApi, TResult>(
        Func<HttpCore, TApi> createApi, Func<TApi, Task<TResult>> send, string method, string path,
        string response = """{"no":0,"data":{}}""")
    {
        var handler = new TransportParityCapturingHttpMessageHandler(_ => ForumLookupTestTransport.JsonResponse(response));
        using var client = new HttpClient(handler);
        using var core = new HttpCore(client);
        var api = createApi(core);
        core.SetAccount(new Account { Tbs = "fixture-tbs" });
        var result = await send(api);

        var request = RetainedTransportParitySupport.ObserveRequest(handler.SingleCapture());
        Assert.AreEqual(method, request.Method);
        Assert.AreEqual(path, request.Path);
        if (method == "GET")
        {
            Assert.IsEmpty(request.FormFields);
            return (result, request.QueryFields.ToArray());
        }

        Assert.IsEmpty(request.QueryFields);
        return (result, request.FormFields.ToArray());
    }

    private static void AssertFields(TransportParityField[] fields, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, fields.Select(field => field.DisplayValue).ToArray());
    }
}
