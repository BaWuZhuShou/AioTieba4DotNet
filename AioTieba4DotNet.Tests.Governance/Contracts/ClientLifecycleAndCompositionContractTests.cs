#nullable enable
using System;
using System.Net.Http;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Tests.Platform.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class ClientLifecycleAndCompositionContractTests
{
    [TestMethod]
    public void ClientAndFactoriesExposeTheSameThreeConstructionPaths()
    {
        Assert.IsTrue(typeof(ITiebaClient).IsAssignableFrom(typeof(TiebaClient)));
        Assert.IsTrue(typeof(IDisposable).IsAssignableFrom(typeof(ITiebaClient)));
        Assert.IsTrue(typeof(ITiebaClientFactory).IsAssignableFrom(typeof(TiebaClientFactory)));
        Assert.IsNotNull(typeof(TiebaClientFactory).GetConstructor([typeof(IHttpClientFactory)]));

        Type[][] inputs = [[typeof(string), typeof(string)], [typeof(Account)], [typeof(TiebaOptions)]];
        foreach (var parameters in inputs)
        {
            Assert.IsNotNull(typeof(TiebaClient).GetConstructor(parameters));
            foreach (var factory in new[] { typeof(TiebaClientFactory), typeof(ITiebaClientFactory) })
            {
                var method = factory.GetMethod(nameof(ITiebaClientFactory.CreateClient), parameters);
                Assert.IsNotNull(method);
                Assert.AreEqual(typeof(ITiebaClient), method.ReturnType);
            }
        }
    }

    [TestMethod]
    public void RegistrationExposesServiceCollectionAndOptions()
    {
        var method = typeof(DependencyInjection).GetMethod(nameof(DependencyInjection.AddAioTiebaClient),
            [typeof(IServiceCollection), typeof(Action<TiebaOptions>)]);
        Assert.IsNotNull(method);
        Assert.IsTrue(method.IsStatic);
        Assert.AreEqual(typeof(IServiceCollection), method.ReturnType);
        Assert.IsTrue(method.GetParameters()[1].IsOptional);
    }

    [TestMethod]
    public void RootClientExposesSixModuleContracts()
    {
        var client = typeof(ITiebaClient);
        Assert.HasCount(6, client.GetProperties());
        Assert.AreEqual(typeof(IForumModule), client.GetProperty("Forums")?.PropertyType);
        Assert.AreEqual(typeof(IThreadModule), client.GetProperty("Threads")?.PropertyType);
        Assert.AreEqual(typeof(IUserModule), client.GetProperty("Users")?.PropertyType);
        Assert.AreEqual(typeof(IAdminModule), client.GetProperty("Admins")?.PropertyType);
        Assert.AreEqual(typeof(IMessagesModule), client.GetProperty("Messages")?.PropertyType);
        Assert.AreEqual(typeof(IClientModule), client.GetProperty("Client")?.PropertyType);
    }
}
