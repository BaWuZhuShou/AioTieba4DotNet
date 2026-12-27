#nullable enable
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Tests.Platform.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
[TestCategory(OnlineTestContractCategories.ProjectLayout)]
public sealed class OnlineProjectLayoutContractTests
{
    [TestMethod]
    public void DirectoryBuildPropsOwnsTheTestProjectProperties()
    {
        var props = XDocument.Load(RepositoryPaths.GetDirectoryBuildPropsPath());
        var properties = props.Descendants("PropertyGroup").Elements().Select(property => property.Name.LocalName).ToArray();

        Assert.Contains(OnlineTestProjectBaseline.OnlineTestProjectProperty, properties);
        Assert.Contains(OnlineTestProjectBaseline.OnlineScenarioProjectProperty, properties);
        Assert.Contains(OnlineTestProjectBaseline.OnlineContractProjectProperty, properties);
        foreach (var propertyName in OnlineTestProjectBaseline.CentralizedPropertyNames)
            Assert.Contains(propertyName, properties);
    }

    [TestMethod]
    public void RepoLevelBaselineCentralizesCommonOnlineTestPackagesAndCompileItems()
    {
        var targets = XDocument.Load(RepositoryPaths.GetDirectoryBuildTargetsPath());
        var packages = XDocument.Load(RepositoryPaths.GetDirectoryPackagesPropsPath());

        foreach (var packageReference in OnlineTestProjectBaseline.CentralizedPackageReferences)
        {
            Assert.HasCount(1, targets.Descendants("PackageReference")
                .Where(item => item.Attribute("Include")?.Value == packageReference).ToArray(), packageReference);
            Assert.HasCount(1, packages.Descendants("PackageVersion")
                .Where(item => item.Attribute("Include")?.Value == packageReference).ToArray(), packageReference);
        }

        var testCompile = targets.Root!.Elements("ItemGroup")
            .Where(group => group.Attribute("Condition")?.Value == "'$(IsOnlineTestProject)' == 'true'")
            .Elements("Compile").ToArray();
        Assert.Contains(OnlineTestProjectBaseline.SourceCompileInclude, testCompile.Attributes("Include").Select(a => a.Value));
        Assert.Contains(OnlineTestProjectBaseline.SourceCompileRemove, testCompile.Attributes("Remove").Select(a => a.Value));
    }

    [TestMethod]
    public void NewProjectFilesConsumeTheCentralizedBaselineWithoutLocalDuplicates()
    {
        foreach (var projectName in OnlineTestProjectTopology.TestProjectNames)
        {
            var snapshot = ProjectFileSnapshot.Load(projectName);

            foreach (var propertyName in OnlineTestProjectBaseline.CentralizedPropertyNames)
                Assert.IsFalse(
                    snapshot.HasProperty(propertyName),
                    $"Project '{projectName}' should inherit '{propertyName}' from the repo-level online test baseline.");

            string[] localPackages = projectName == OnlineTestProjectTopology.Governance ? ["coverlet.msbuild"] : [];
            CollectionAssert.AreEquivalent(localPackages, snapshot.PackageReferences, projectName);
            Assert.IsEmpty(snapshot.CompileIncludes, $"Project '{projectName}' should inherit compile globs from Directory.Build.targets.");
            Assert.IsEmpty(snapshot.CompileRemovals, $"Project '{projectName}' should inherit compile removals from Directory.Build.targets.");
        }
    }

    [TestMethod]
    [DataRow(OnlineTestProjectTopology.Platform, false, "")]
    [DataRow(OnlineTestProjectTopology.Governance, true, "")]
    [DataRow(OnlineTestProjectTopology.Online, true, "TestCategory=Tier:Safe")]
    public void EvaluatedProjectsKeepTheirTestRolesSourcesAndReferences(string projectName, bool isTest, string filter)
    {
        var evaluation = ProjectFileSnapshot.Evaluate(projectName, OnlineTestProjectTopology.Configuration);
        var properties = evaluation.GetProperty("Properties");
        var items = evaluation.GetProperty("Items");

        Assert.AreEqual("net11.0", properties.GetProperty("TargetFramework").GetString(), projectName);
        Assert.AreEqual("false", properties.GetProperty("IsPackable").GetString(), projectName);
        var testFlag = properties.GetProperty("IsTestProject").GetString();
        Assert.IsTrue(isTest ? testFlag == "true" : testFlag is "" or "false", $"{projectName}: IsTestProject={testFlag}");
        Assert.AreEqual(filter, properties.GetProperty("VSTestTestCaseFilter").GetString(), projectName);

        var packages = items.GetProperty("PackageReference").EnumerateArray().ToArray();
        string[] expected = isTest ? OnlineTestProjectBaseline.CentralizedPackageReferences : ["MSTest.TestFramework"];
        if (projectName == OnlineTestProjectTopology.Governance)
        {
            expected = [.. expected, "coverlet.msbuild"];
            var coverlet = packages.Single(item => item.GetProperty("Identity").GetString() == "coverlet.msbuild");
            Assert.AreEqual("all", coverlet.GetProperty("PrivateAssets").GetString());
        }
        CollectionAssert.AreEquivalent(expected,
            packages.Select(static item => item.GetProperty("Identity").GetString()).ToArray(), $"{projectName}: PackageReference");

        CollectionAssert.AreEquivalent(OnlineTestProjectTopology.GetSourceFiles(projectName),
            items.GetProperty("Compile").EnumerateArray().Select(FullPath).ToArray(), $"{projectName}: Compile");
        AssertProjectReferences(projectName, items.GetProperty("ProjectReference").EnumerateArray().ToArray());
    }

    private static void AssertProjectReferences(string projectName, JsonElement[] references)
    {
        foreach (var reference in references)
        {
            if (reference.TryGetProperty("BuildReference", out var build))
                Assert.AreEqual("true", build.GetString(), FullPath(reference));
            if (reference.TryGetProperty("ReferenceOutputAssembly", out var output))
                Assert.IsTrue(output.GetString() is "true" or "false", FullPath(reference));
            if (IsBuildOnly(reference))
            {
                foreach (var key in new[] { "AdditionalProperties", "SetConfiguration" })
                    Assert.IsFalse(reference.TryGetProperty(key, out var value),
                        $"{FullPath(reference)} should inherit {OnlineTestProjectTopology.Configuration}, got {key}={value}");
            }
        }

        string[] compileReferences = projectName == OnlineTestProjectTopology.Platform
            ? []
            : [RepositoryPaths.GetProjectFilePath("AioTieba4DotNet"), RepositoryPaths.GetProjectFilePath(OnlineTestProjectTopology.Platform)];
        if (projectName == OnlineTestProjectTopology.Governance)
            compileReferences = [.. compileReferences, RepositoryPaths.GetProjectFilePath("ProtoGenerator")];
        string[] buildOnlyReferences = projectName == OnlineTestProjectTopology.Governance
            ? [RepositoryPaths.GetProjectFilePath(OnlineTestProjectTopology.Online)]
            : [];
        CollectionAssert.AreEquivalent(compileReferences,
            references.Where(item => !IsBuildOnly(item)).Select(FullPath).ToArray(), $"{projectName}: compile references");
        CollectionAssert.AreEquivalent(buildOnlyReferences,
            references.Where(IsBuildOnly).Select(FullPath).ToArray(), $"{projectName}: build-only references");
    }

    private static bool IsBuildOnly(JsonElement item) =>
        item.TryGetProperty("ReferenceOutputAssembly", out var output) && output.GetString() == "false";

    private static string FullPath(JsonElement item) => Path.GetFullPath(item.GetProperty("FullPath").GetString()!);
}
