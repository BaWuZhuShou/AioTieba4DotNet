#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Tests.Platform.Execution;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
public sealed class OnlineDiscoverySafetyTests
{
    [TestMethod]
    public void ForumScenarioGroupsSeparateMutationFromMedia()
    {
        var rows = DiscoverableOnlineTestApiCategoryContract.DiscoverableTests;
        var media = rows.Single(row => row.TestMethod.Name == "GetImageBytesAsyncDedicatedForumImageProbeReturnsRawBytes");
        var follow = rows.Single(row => row.TestMethod.Name == "FollowAsyncDedicatedForumNameUsesCompensationAudit");

        Assert.AreEqual("ForumMediaScenarioTests", media.TestClass.Name);
        Assert.AreEqual("ForumRelationScenarioTests", follow.TestClass.Name);
        Assert.IsTrue(follow.Categories.Contains("Tier:Safe"));
    }

    [TestMethod]
    public void EveryOnlineTestClassRequiresTheExecutionGuard()
    {
        foreach (var project in OnlineTestProjectTopology.ScenarioProjectNames)
        {
            var assembly = ScenarioAssembly.Load(project, OnlineTestProjectTopology.Configuration);
            var classes = DiscoverableOnlineTestApiCategoryContract.TestClasses(assembly).ToArray();
            Assert.IsNotEmpty(classes, project);
            foreach (var type in classes)
                Assert.IsTrue(typeof(OnlineExecutionTestBase).IsAssignableFrom(type), type.FullName);
        }
    }

    [TestMethod]
    public void WebSocketProofsAreGuardedOnlineScenarios()
    {
        const string suffix = "WebSocketOnlyModeUsesLiveWebSocketWithoutHttpFallback";
        var rows = DiscoverableOnlineTestApiCategoryContract.DiscoverableTests;
        var ws = rows.Where(row => row.TestMethod.Name.EndsWith(suffix, StringComparison.Ordinal)).ToArray();

        Assert.HasCount(2, ws);
        Assert.IsTrue(ws.All(x => x.Categories.Contains("Tier:Safe")));
        foreach (var method in new[] { "GetThreadsAsync", "GetPostsAsync" })
        {
            var row = ws.Single(x => x.TestMethod.Name == method + suffix);
            CollectionAssert.AreEquivalent(new[] { $"Api:Threads.{method}" },
                row.Categories.Where(category => category.StartsWith("Api:", StringComparison.Ordinal)).ToArray());
        }

        foreach (var row in rows)
        {
            var tiers = row.Categories.Where(category => category.StartsWith("Tier:", StringComparison.Ordinal)).ToArray();
            Assert.HasCount(1, tiers, row.DisplayName);
            if (typeof(OnlineSafeExecutionTestBase).IsAssignableFrom(row.TestClass))
                Assert.AreEqual("Tier:Safe", tiers[0], row.DisplayName);
            else
            {
                Assert.IsTrue(typeof(OnlineRestrictedExecutionTestBase).IsAssignableFrom(row.TestClass), row.DisplayName);
                Assert.AreEqual("Tier:Restricted", tiers[0], row.DisplayName);
            }
        }

        Assert.IsNull(typeof(OnlineDiscoverySafetyTests).Assembly.GetType(
            "AioTieba4DotNet.Tests.Governance.Contracts.ThreadWebSocketOnlineContractTests"));
    }
}

// 此类只继承测试方法，用于复现按 DeclaredOnly 方法行推导类型时的遗漏。
[TestClass]
public sealed class InheritedOnlyFixture : DiscoveryFixtureBase { }

public abstract class DiscoveryFixtureBase
{
    [TestMethod]
    public void InheritedMethodsStillRequireAClassGuard()
    {
        var classes = DiscoverableOnlineTestApiCategoryContract.TestClasses(GetType().Assembly);
        Assert.Contains(GetType(), classes.ToArray());
    }
}
