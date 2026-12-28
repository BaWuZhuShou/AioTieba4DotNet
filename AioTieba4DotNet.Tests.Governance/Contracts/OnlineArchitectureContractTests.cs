#nullable enable
using System;
using System.Collections.Generic;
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
    [DataRow("net10.0")]
    [DataRow("net11.0")]
    public void LibraryDoesNotReferenceTheGenerator(string targetFramework)
    {
        var evaluation = ProjectFileSnapshot.Evaluate("AioTieba4DotNet", OnlineTestProjectTopology.Configuration, targetFramework);
        Assert.AreEqual(targetFramework, evaluation.GetProperty("Properties").GetProperty("TargetFramework").GetString(),
            $"AioTieba4DotNet ({targetFramework}): evaluated target framework");
        var references = evaluation.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray()
            .Select(item => Path.GetFullPath(item.GetProperty("FullPath").GetString()!)).ToArray();
        Assert.DoesNotContain(RepositoryPaths.GetProjectFilePath("ProtoGenerator"), references,
            $"AioTieba4DotNet ({targetFramework}): unexpected ProtoGenerator project reference");
    }

    [TestMethod]
    public void BuildDirectoriesAreWholeSegments()
    {
        Assert.IsTrue(RepositoryPaths.IsBuildArtifact("a/obj/X.cs"));
        Assert.IsTrue(RepositoryPaths.IsBuildArtifact(@"a\bin\X.cs"));
        Assert.IsTrue(RepositoryPaths.IsBuildArtifact(@"TestResults\run/X.cs"));
        Assert.IsTrue(RepositoryPaths.IsBuildArtifact("a/BIN/X.cs"));
        Assert.IsFalse(RepositoryPaths.IsBuildArtifact("a/object/X.cs"));
        Assert.IsFalse(RepositoryPaths.IsBuildArtifact(@"a\Binary\X.cs"));
        Assert.IsFalse(RepositoryPaths.IsBuildArtifact("a/MyTestResults/X.cs"));
    }

    [TestMethod]
    public void MissingOrWrongScenarioAssemblyCannotFallBack()
    {
        var missingPath = Path.Combine(AppContext.BaseDirectory, "missing-online.dll");
        var missing = Assert.ThrowsExactly<FileNotFoundException>(() => ScenarioAssembly.Resolve(
            missingPath, OnlineTestProjectTopology.Online, "Release"));
        Assert.Contains(missingPath, missing.Message);
        Assert.Contains("Release", missing.Message);

        var invalidPath = RepositoryPaths.GetSolutionPath();
        var invalid = Assert.ThrowsExactly<InvalidDataException>(() => ScenarioAssembly.Resolve(
            invalidPath, OnlineTestProjectTopology.Online, "Release"));
        Assert.Contains(invalidPath, invalid.Message);
        Assert.Contains("Release", invalid.Message);
        Assert.IsInstanceOfType<BadImageFormatException>(invalid.InnerException);

        var governance = typeof(OnlineArchitectureContractTests).Assembly;
        var wrongName = Assert.ThrowsExactly<InvalidDataException>(() => ScenarioAssembly.Resolve(
            governance.Location, OnlineTestProjectTopology.Online, "Release"));
        Assert.Contains(governance.Location, wrongName.Message);
        Assert.Contains(OnlineTestProjectTopology.Online, wrongName.Message);

        var wrongConfiguration = Assert.ThrowsExactly<InvalidDataException>(() => ScenarioAssembly.Resolve(
            governance.Location, OnlineTestProjectTopology.Governance, "OtherConfiguration"));
        Assert.Contains(governance.Location, wrongConfiguration.Message);
        Assert.Contains("OtherConfiguration", wrongConfiguration.Message);
    }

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
    public void ProjectShellsContainSourceFiles()
    {
        foreach (var projectName in OnlineTestProjectTopology.ProjectNames)
        {
            var sourceFiles = OnlineTestProjectTopology.GetSourceFiles(projectName);
            Assert.IsNotEmpty(sourceFiles, $"Project '{projectName}' should keep at least one source file in its shell.");
        }
    }

    [TestMethod]
    public void DiscoveredScenariosComeFromTheBuildManifest()
    {
        var manifest = Path.Combine(AppContext.BaseDirectory, "online-target.txt");
        var targets = File.ReadAllLines(manifest);
        Assert.HasCount(1, targets);
        Assert.IsTrue(Path.IsPathFullyQualified(targets[0]), manifest);
        var assemblies = DiscoverableOnlineTestApiCategoryContract.DiscoverableTests
            .Select(test => test.TestClass.Assembly.Location).Distinct().ToArray();
        CollectionAssert.AreEqual(targets, assemblies);
    }

    [TestMethod]
    public void DiscoveredScenarioCategoriesRejectElementReplacement()
    {
        var test = DiscoverableOnlineTestApiCategoryContract.DiscoverableTests[0];
        IList<string> categories = test.Categories;
        var originalCategory = categories[0];

        Assert.ThrowsExactly<NotSupportedException>(() => categories[0] = originalCategory, test.DisplayName);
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
}
