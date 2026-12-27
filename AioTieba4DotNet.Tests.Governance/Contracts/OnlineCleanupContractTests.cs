#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Tests.Platform.Execution;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
public sealed class OnlineCleanupContractTests
{
    [TestMethod]
    [TestCategory(OnlineTestContractCategories.Cleanup)]
    public async Task CompensationLifecycleRegistersCreatedAndMutatedArtifactsAndPublishesCompensationAudit()
    {
        var executedCompensations = new List<string>();
        var probe = new CompensationAuditProbe();

        probe.ExecuteSafe("cleanup contract success probe", scope =>
        {
            var createdArtifact = scope.Compensation.RecordCreatedArtifact(
                OnlineTestFeatureCategories.ThreadWrite,
                "thread",
                1001L,
                "temporary owned thread for compensation contract coverage");
            var mutatedArtifact = scope.Compensation.RecordMutatedArtifact(
                OnlineTestFeatureCategories.UserSocial,
                "forum-follow",
                "forum:csharp",
                "temporary follow relation for compensation contract coverage");

            scope.Compensation.Register(
                createdArtifact,
                "delete temporary owned thread",
                "thread deleted",
                _ =>
                {
                    executedCompensations.Add("thread");
                    return ValueTask.CompletedTask;
                });
            scope.Compensation.Register(
                mutatedArtifact,
                "revert temporary follow relation",
                "forum unfollowed",
                _ =>
                {
                    executedCompensations.Add("follow");
                    return ValueTask.CompletedTask;
                });
        });

        await probe.DisposeAsync();

        var audit = probe.PublishedAudit;
        Assert.IsNotNull(audit);
        Assert.AreEqual(OnlineExecutionContracts.CompensationAudit, audit.AuditCategory);
        Assert.IsTrue(audit.Succeeded, "Successful compensation work should produce a passing CompensationAudit.");
        Assert.HasCount(2, audit.RecordedArtifacts);
        Assert.HasCount(2, audit.CompensationResults);
        Assert.IsEmpty(audit.UnreconciledArtifacts);
        CollectionAssert.AreEquivalent(new[] { "thread", "follow" }, executedCompensations);
        Assert.IsTrue(
            audit.CompensationResults.All(static result => result.Status == OnlineCompensationActionStatus.Succeeded),
            "All registered compensation actions should be reported as succeeded.");

        var auditDisplay = string.Join(Environment.NewLine, audit.ToDisplayLines());
        Assert.Contains(OnlineExecutionContracts.CompensationAudit, auditDisplay);
        Assert.Contains("unreconciled: none", auditDisplay);
    }

    [TestMethod]
    [TestCategory(OnlineTestContractCategories.Cleanup)]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ScenarioCleansUpOnceBeforeDisposingItsResourceEvenOnEarlyExit(bool exitEarly)
    {
        var probe = new CompensationAuditProbe();
        var resource = new MemoryStream();
        var cleanupCount = 0;

        async Task RunScenarioAsync()
        {
            using var stream = resource;
            await using var cleanup = probe.Scope;
            var artifact = cleanup.RecordMutatedArtifact(OnlineTestFeatureCategories.Moderation, "post", 1001L, "hidden post");
            cleanup.Register(artifact, "restore visibility", "post visible", _ =>
            {
                stream.WriteByte(1);
                cleanupCount++;
                return ValueTask.CompletedTask;
            });

            if (exitEarly)
                Assert.Inconclusive("Simulated missing verification data after a successful write.");

            await cleanup.ExecuteAsync();
        }

        if (exitEarly)
            await Assert.ThrowsExactlyAsync<AssertInconclusiveException>(RunScenarioAsync);
        else
            await RunScenarioAsync();

        Assert.IsFalse(resource.CanWrite);
        var audit = probe.PublishedAudit;
        Assert.IsNotNull(audit);
        Assert.IsTrue(audit.Succeeded);
        Assert.HasCount(1, audit.CompensationResults);
        await probe.DisposeAsync();
        Assert.AreSame(audit, probe.PublishedAudit);
        Assert.AreEqual(1, cleanupCount);
    }

    [TestMethod]
    [TestCategory(OnlineTestContractCategories.Cleanup)]
    public async Task CompensationLifecycleRemainsPerTestScopedWithoutSharedLedgerState()
    {
        var firstProbe = new CompensationAuditProbe();
        firstProbe.ExecuteSafe("first compensation scope probe", scope =>
        {
            var createdArtifact = scope.Compensation.RecordCreatedArtifact(
                OnlineTestFeatureCategories.ThreadWrite,
                "thread",
                2002L,
                "first per-test compensation artifact");
            scope.Compensation.Register(
                createdArtifact,
                "delete first per-test artifact",
                "thread deleted",
                _ => ValueTask.CompletedTask);
        });

        await firstProbe.DisposeAsync();

        var secondProbe = new CompensationAuditProbe();
        await secondProbe.DisposeAsync();

        var firstAudit = firstProbe.PublishedAudit;
        var secondAudit = secondProbe.PublishedAudit;

        Assert.IsNotNull(firstAudit);
        Assert.IsNotNull(secondAudit);
        Assert.HasCount(1, firstAudit.RecordedArtifacts);
        Assert.HasCount(1, firstAudit.CompensationResults);
        Assert.HasCount(0, secondAudit.RecordedArtifacts);
        Assert.HasCount(0, secondAudit.CompensationResults);
        Assert.IsEmpty(secondAudit.UnreconciledArtifacts);
        Assert.AreEqual(OnlineExecutionContracts.CompensationAudit, secondAudit.AuditCategory);
    }

    private sealed class CompensationAuditProbe : OnlineSafeExecutionTestBase
    {
        public CompensationAuditProbe() : base(SyntheticOnlineEnvironment.Create()) { }

        public OnlineTestCompensationScope Scope => Compensation;

        public OnlineCompensationAudit? PublishedAudit => LastCompensationAudit;

        public new void ExecuteSafe(
            string operationName,
            Action<OnlineExecutionScope> action,
            OnlineExecutionCapability capability = OnlineExecutionCapability.None)
        {
            base.ExecuteSafe(operationName, action, capability);
        }
    }
}
