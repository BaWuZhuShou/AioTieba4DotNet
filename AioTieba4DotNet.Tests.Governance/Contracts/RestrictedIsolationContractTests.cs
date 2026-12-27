#nullable enable
using System;
using System.Linq;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Tests.Platform.Execution;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
[TestCategory(OnlineTestContractCategories.RestrictedIsolation)]
public sealed class RestrictedIsolationContractTests
{
    [TestMethod]
    public void OnlineScenariosRunSeriallyWithoutTestDependencies()
    {
        var tests = DiscoverableOnlineTestApiCategoryContract.DiscoverableTests;
        Assert.IsNotEmpty(tests);

        foreach (var assembly in tests.Select(test => test.TestClass.Assembly).Distinct())
            Assert.IsTrue(assembly.IsDefined(typeof(DoNotParallelizeAttribute), inherit: false), assembly.FullName);

        foreach (var test in tests)
        {
            Assert.IsFalse(test.TestClass.IsDefined(typeof(DependsOnAttribute), inherit: true), test.DisplayName);
            Assert.IsFalse(test.TestMethod.IsDefined(typeof(DependsOnAttribute), inherit: true), test.DisplayName);
        }
    }

    [TestMethod]
    public void EachOnlineScenarioUsesItsFeaturesTierAndExecutionGate()
    {
        var tests = DiscoverableOnlineTestApiCategoryContract.DiscoverableTests;
        var features = tests.SelectMany(test => test.Categories)
            .Where(category => category.StartsWith("Feature:", StringComparison.Ordinal)).Distinct().ToArray();
        CollectionAssert.AreEquivalent(OnlineTestFeatureCategories.All, features);

        foreach (var test in tests)
        {
            var categories = test.Categories;
            var feature = categories.Where(category => category.StartsWith("Feature:", StringComparison.Ordinal)).ToArray();
            Assert.HasCount(1, feature, test.DisplayName);
            var capability = feature[0] switch
            {
                OnlineTestFeatureCategories.Moderation => OnlineTestCapabilityCategories.Moderation,
                OnlineTestFeatureCategories.Admin => OnlineTestCapabilityCategories.Admin,
                _ => null
            };

            var expectedTier = capability is null ? OnlineTestTierCategories.Safe : OnlineTestTierCategories.Restricted;
            var tiers = categories.Where(category => category.StartsWith("Tier:", StringComparison.Ordinal)).ToArray();
            CollectionAssert.AreEqual(new[] { expectedTier }, tiers, test.DisplayName);
            if (capability is null)
            {
                Assert.IsTrue(test.TestClass.IsSubclassOf(typeof(OnlineSafeExecutionTestBase)), test.DisplayName);
                Assert.DoesNotContain(OnlineTestCapabilityCategories.Admin, categories, test.DisplayName);
                Assert.DoesNotContain(OnlineTestCapabilityCategories.Moderation, categories, test.DisplayName);
            }
            else
            {
                Assert.IsTrue(test.TestClass.IsSubclassOf(typeof(OnlineRestrictedExecutionTestBase)), test.DisplayName);
                Assert.Contains(capability, categories, test.DisplayName);
            }
        }
    }
}
