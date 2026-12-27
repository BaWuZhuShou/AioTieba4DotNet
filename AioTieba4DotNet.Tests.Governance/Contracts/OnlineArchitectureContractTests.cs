#nullable enable
using System;
using System.IO;
using System.Linq;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Tests.Platform.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class OnlineArchitectureContractTests
{
    [TestMethod]
    public void SolutionMembershipContainsCurrentProjectShells()
    {
        var solutionText = File.ReadAllText(RepositoryPaths.GetSolutionPath());

        foreach (var projectName in OnlineTestProjectTopology.ProjectNames)
        {
            Assert.IsTrue(
                Directory.Exists(RepositoryPaths.GetProjectDirectory(projectName)),
                $"Expected project directory '{projectName}' to exist for the current online test topology.");
            Assert.IsTrue(
                File.Exists(RepositoryPaths.GetProjectFilePath(projectName)),
                $"Expected project file '{projectName}.csproj' to exist for the current online test topology.");
            Assert.Contains(
                $"\"{projectName}\", \"{projectName}\\{projectName}.csproj\"",
                solutionText);
        }
    }

    [TestMethod]
    public void ProjectShellsContainMinimalSourceAndNewReferencesOnly()
    {
        var productReference = "..\\AioTieba4DotNet\\AioTieba4DotNet.csproj";
        var platformReference = "..\\AioTieba4DotNet.Tests.Platform\\AioTieba4DotNet.Tests.Platform.csproj";

        foreach (var projectName in OnlineTestProjectTopology.ProjectNames)
        {
            var sourceFiles = Directory.EnumerateFiles(
                    RepositoryPaths.GetProjectDirectory(projectName),
                    "*.cs",
                    SearchOption.AllDirectories)
                .Where(static path => !path.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase))
                .Where(static path => !path.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase))
                .Where(static path => !path.Contains("\\TestResults\\", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            Assert.IsNotEmpty(sourceFiles, $"Project '{projectName}' should keep at least one source file in its shell.");
        }

        CollectionAssert.AreEqual(
            System.Array.Empty<string>(),
            ProjectFileSnapshot.Load(OnlineTestProjectTopology.Platform).ProjectReferences,
            "The platform support project should remain a plain class library with no project-to-project dependencies.");
        CollectionAssert.AreEqual(
            new[] { productReference, platformReference },
            ProjectFileSnapshot.Load(OnlineTestProjectTopology.Governance).ProjectReferences);

        foreach (var projectName in OnlineTestProjectTopology.ScenarioProjectNames)
        {
            CollectionAssert.AreEqual(
                new[] { productReference, platformReference },
                ProjectFileSnapshot.Load(projectName).ProjectReferences,
                $"Project '{projectName}' should reference only the product and platform owners.");
        }
    }

    [TestMethod]
    public void MetadataVocabularyMatchesCurrentTopologyContract()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestContractCategories.Architecture,
                OnlineTestContractCategories.Environment,
                OnlineTestContractCategories.Gating,
                OnlineTestContractCategories.ProjectLayout,
                OnlineTestContractCategories.Style,
                OnlineTestContractCategories.Cleanup,
                OnlineTestContractCategories.CleanupFailure,
                OnlineTestContractCategories.RestrictedIsolation,
                OnlineTestContractCategories.ThreadWriteCleanupFailure
            },
            OnlineTestContractCategories.All);
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestFeatureCategories.ForumFoundation,
                OnlineTestFeatureCategories.ForumExtensions,
                OnlineTestFeatureCategories.ThreadRead,
                OnlineTestFeatureCategories.ThreadWrite,
                OnlineTestFeatureCategories.UserSocial,
                OnlineTestFeatureCategories.Messaging,
                OnlineTestFeatureCategories.Moderation,
                OnlineTestFeatureCategories.Admin
            },
            OnlineTestFeatureCategories.All);
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestTierCategories.Safe,
                OnlineTestTierCategories.Restricted
            },
            OnlineTestTierCategories.All);
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestStageCategories.ForumFoundation,
                OnlineTestStageCategories.ForumExtensions,
                OnlineTestStageCategories.ThreadRead,
                OnlineTestStageCategories.UserSocial,
                OnlineTestStageCategories.Messaging,
                OnlineTestStageCategories.ThreadWrite,
                OnlineTestStageCategories.ModerationRestricted,
                OnlineTestStageCategories.AdminRestricted
            },
            OnlineTestStageCategories.All);
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestCapabilityCategories.Authenticated,
                OnlineTestCapabilityCategories.Messaging,
                OnlineTestCapabilityCategories.Moderation,
                OnlineTestCapabilityCategories.Admin
            },
            OnlineTestCapabilityCategories.All);
        CollectionAssert.AreEquivalent(PublicApiCoverageMatrixContract.AllowedFirstClassApiCategories, OnlineTestApiCategories.All);
        Assert.IsTrue(
            OnlineTestApiCategories.All.All(OnlineTestApiCategories.IsWellFormedFirstClassCategory),
            $"Every first-class API category must follow the explicit '{OnlineTestApiCategories.FirstClassNamingRule}' rule.");
        CollectionAssert.AreEquivalent(
            PublicApiCoverageMatrixContract.AllowedFirstClassApiCategories,
            PublicApiCoverageMatrixContract.ClaimedFirstClassApiCategories,
            "The canonical matrix and the filterable first-class Api:* claims must stay in sync.");
    }

    [TestMethod]
    public void PublicApiCoverageMatrixListsEachDeferredMemberOnce()
    {
        var deferredMembers = PublicApiCoverageMatrixContract.Rows
            .Where(static row => row.Disposition == PublicApiCoverageMatrixContract.DeferredWithRationaleDisposition)
            .Select(static row => row.ApiMember)
            .ToArray();

        CollectionAssert.AreEquivalent(
            new[]
            {
                "`IForumModule.SignAsync(string fname, CancellationToken cancellationToken = default)`",
                "`IForumModule.SignForumsAsync(CancellationToken cancellationToken = default)`",
                "`IForumModule.SignGrowthAsync(CancellationToken cancellationToken = default)`",
                "`IThreadModule.MoveAsync(string fname, long tid, int toTabId, int fromTabId = 0, CancellationToken cancellationToken = default)`",
                "`IUserModule.RemoveFanAsync(long userId, CancellationToken cancellationToken = default)`",
                "`IUserModule.SetNicknameAsync(string nickName, CancellationToken cancellationToken = default)`",
                "`IUserModule.SetProfileAsync(string nickName, string sign, Gender gender, CancellationToken cancellationToken = default)`",
                "`IMessagesModule.SendChatroomMessageAsync(long chatroomId, ulong forumId, string text, IReadOnlyList<long>? atUserIds = null, int robotCode = -1, CancellationToken cancellationToken = default)`",
                "`IMessagesModule.SetMessageReadAsync(WsMessage message, CancellationToken cancellationToken = default)`",
                "`IAdminModule.AddBawuAsync(string fname, string userName, BawuType bawuType, CancellationToken cancellationToken = default)`",
                "`IAdminModule.DelBawuAsync(string fname, string portrait, BawuType bawuType, CancellationToken cancellationToken = default)`",
                "`IAdminModule.AddBawuBlacklistAsync(string fname, long userId, CancellationToken cancellationToken = default)`",
                "`IAdminModule.DelBawuBlacklistAsync(string fname, long userId, CancellationToken cancellationToken = default)`",
                "`IAdminModule.SetBawuPermAsync(string fname, string portrait, BawuPermType permissions, CancellationToken cancellationToken = default)`",
                "`IAdminModule.HandleUnblockAppealsAsync(string fname, IReadOnlyList<long> appealIds, bool refuse = false, CancellationToken cancellationToken = default)`"
            },
            deferredMembers,
            "公开 API 覆盖矩阵应逐项列出暂缓在线验证的接口，并说明原因。");
    }

    [TestMethod]
    public void PublicApiCoverageMatrixRejectsIndirectOfflineDeferredAndUncoveredApiClaims()
    {
        foreach (var row in PublicApiCoverageMatrixContract.Rows)
        {
            var claimedCategories = PublicApiCoverageMatrixContract.GetClaimedFirstClassApiCategories(row);

            if (PublicApiCoverageMatrixContract.IsDirectOnlineFirstClassApiEligible(row))
            {
                CollectionAssert.AreEqual(
                    new[] { PublicApiCoverageMatrixContract.CreateExpectedFirstClassApiCategory(row) },
                    claimedCategories,
                    $"Matrix row '{row.ApiMember}' at line {row.LineNumber} must advertise exactly one truthful first-class Api:* category.");
                continue;
            }

            Assert.IsEmpty(
                claimedCategories,
                $"Matrix row '{row.ApiMember}' at line {row.LineNumber} must not advertise a filterable Api:* claim because it is not a direct online first-class coverage row.");
        }
    }

    [TestMethod]
    public void FirstClassApiCategoriesResolveToDiscoverableRunnableScenarioTests()
    {
        CollectionAssert.AreEquivalent(
            PublicApiCoverageMatrixContract.AllowedFirstClassApiCategories,
            DiscoverableOnlineTestApiCategoryContract.DiscoverableFirstClassApiCategories,
            "Matrix-backed first-class Api:* categories must map exactly to discoverable Online test usage with no missing or unexpected filter surface.");

        foreach (var category in PublicApiCoverageMatrixContract.AllowedFirstClassApiCategories)
        {
            var tests = DiscoverableOnlineTestApiCategoryContract.GetTestsForCategory(category);
            Assert.IsTrue(
                tests.Length > 0,
                $"First-class Api:* category '{category}' must resolve to at least one discoverable runnable test in the Online scenario project.");
        }
    }

    [TestMethod]
    [TestCategory(OnlineTestTierCategories.Safe)]
    public void DefaultExecutionRemainsSafeOnly()
    {
        CollectionAssert.AreEqual(new[] { OnlineTestTierCategories.Safe }, OnlineSuiteExecutionContract.DefaultTierCategories);
        CollectionAssert.AreEqual(new[] { OnlineTestSuiteCategories.SafeOrdered }, OnlineSuiteExecutionContract.DefaultSuiteCategories);
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestStageCategories.ForumFoundation,
                OnlineTestStageCategories.ForumExtensions,
                OnlineTestStageCategories.ThreadRead,
                OnlineTestStageCategories.UserSocial,
                OnlineTestStageCategories.Messaging,
                OnlineTestStageCategories.ThreadWrite
            },
            OnlineSuiteExecutionContract.SafeOrderedStageCategories);
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestFeatureCategories.ForumFoundation,
                OnlineTestFeatureCategories.ForumExtensions,
                OnlineTestFeatureCategories.ThreadRead,
                OnlineTestFeatureCategories.UserSocial,
                OnlineTestFeatureCategories.Messaging,
                OnlineTestFeatureCategories.ThreadWrite
            },
            OnlineSuiteExecutionContract.FeatureMatrix
                .Where(static entry => entry.TierCategory == OnlineTestTierCategories.Safe)
                .Select(static entry => entry.FeatureCategory)
                .ToArray());

        Assert.DoesNotContain(OnlineTestTierCategories.Restricted, OnlineSuiteExecutionContract.DefaultTierCategories);
        Assert.DoesNotContain(
            OnlineTestSuiteCategories.RestrictedOrdered,
            OnlineSuiteExecutionContract.DefaultSuiteCategories);
    }

    [TestMethod]
    [TestCategory(OnlineTestTierCategories.Restricted)]
    public void RestrictedExecutionRemainsExplicitOptIn()
    {
        var restrictedEntries = OnlineSuiteExecutionContract.FeatureMatrix
            .Where(static entry => entry.TierCategory == OnlineTestTierCategories.Restricted)
            .ToArray();

        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestTierCategories.Restricted,
                OnlineTestSuiteCategories.RestrictedOrdered
            },
            OnlineSuiteExecutionContract.RestrictedOptInCategories);
        CollectionAssert.AreEqual(
            new[]
            {
                OnlineTestStageCategories.ModerationRestricted,
                OnlineTestStageCategories.AdminRestricted
            },
            OnlineSuiteExecutionContract.RestrictedOrderedStageCategories);

        Assert.HasCount(2, restrictedEntries);
        Assert.IsTrue(
            restrictedEntries.All(static entry => entry.CapabilityCategory is not null),
            "Restricted feature entries must remain explicit opt-in cases with a declared capability.");
        Assert.DoesNotContain(OnlineTestTierCategories.Restricted, OnlineSuiteExecutionContract.DefaultTierCategories);
        Assert.DoesNotContain(
            OnlineTestStageCategories.ModerationRestricted,
            OnlineSuiteExecutionContract.SafeOrderedStageCategories);
        Assert.DoesNotContain(
            OnlineTestStageCategories.AdminRestricted,
            OnlineSuiteExecutionContract.SafeOrderedStageCategories);
    }

}
