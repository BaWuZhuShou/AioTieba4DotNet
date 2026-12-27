#nullable enable
using System.Linq;
using System.Reflection;
using AioTieba4DotNet.Protocols;
using AioTieba4DotNet.Tests.Platform.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class MessageDependencyTests
{
    [TestMethod]
    public void MessageLookupIsNarrow()
    {
        var types = typeof(MessagesProtocol)
            .GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Single().GetParameters().Select(parameter => parameter.ParameterType).ToArray();

        Assert.IsFalse(types.Contains(typeof(IUserProtocol)));
        Assert.IsTrue(types.Contains(typeof(IMessageUserQueries)));
        Assert.IsEmpty(typeof(IMessageUserQueries).GetInterfaces());
        Assert.HasCount(3, typeof(IMessageUserQueries).GetMethods());
        foreach (var query in typeof(IMessageUserQueries).GetMethods())
            Assert.IsTrue(query.GetParameters()[^1].HasDefaultValue, query.Name);
    }
}
