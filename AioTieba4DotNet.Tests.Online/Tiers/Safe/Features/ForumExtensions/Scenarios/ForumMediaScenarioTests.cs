#nullable enable
using System.Threading.Tasks;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Tests.Platform.Configuration;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Tests.Platform.Execution;
using JetBrains.Annotations;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Online.Tiers.Safe.Features.ForumExtensions.Scenarios.ForumScenarioFixtures;

namespace AioTieba4DotNet.Tests.Online.Tiers.Safe.Features.ForumExtensions.Scenarios;

[TestClass]
[TestCategory(OnlineTestFeatureCategories.ForumExtensions)]
[TestCategory(OnlineTestTierCategories.Safe)]
[TestSubject(typeof(TiebaClient))]
public sealed class ForumMediaScenarioTests : OnlineSafeExecutionTestBase
{
    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetPortraitAsync)]
    public Task GetPortraitAsyncDedicatedPortraitReturnsImagePayload()
    {
        return ExecuteSafeAsync(
            "forum extensions portrait sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetPortraitAsyncDedicatedPortraitReturnsImagePayload);
                var portrait = RequireTargetPortrait(scope, operationName);
                var portraitImage = await client.Forums.GetPortraitAsync(portrait, ForumImageSize.Small);

                AssertImageShape(portraitImage);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetImageAsync)]
    public Task GetImageAsyncDedicatedForumImageProbeReturnsImagePayload()
    {
        return ExecuteSafeAsync(
            "forum extensions get-image sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetImageAsyncDedicatedForumImageProbeReturnsImagePayload);
                var imageUrl = RequireForumImageUrl(scope, operationName);
                var forumImage = await client.Forums.GetImageAsync(imageUrl);

                AssertImageShape(forumImage);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetImageBytesAsync)]
    public Task GetImageBytesAsyncDedicatedForumImageProbeReturnsRawBytes()
    {
        return ExecuteSafeAsync(
            "forum extensions image-bytes sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetImageBytesAsyncDedicatedForumImageProbeReturnsRawBytes);
                var imageUrl = RequireForumImageUrl(scope, operationName);
                var forumImageBytes = await client.Forums.GetImageBytesAsync(imageUrl);

                Assert.IsFalse(forumImageBytes.IsEmpty, "Expected the forum image byte probe to download raw bytes.");
                Assert.IsPositive(forumImageBytes.Data.Length);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetImageByHashAsync)]
    public Task GetImageByHashAsyncDedicatedForumImageProbeReturnsImagePayload()
    {
        return ExecuteSafeAsync(
            "forum extensions image-by-hash sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetImageByHashAsyncDedicatedForumImageProbeReturnsImagePayload);
                var imageHash = RequireForumImageHash(scope, operationName);
                var forumImageByHash = await client.Forums.GetImageByHashAsync(imageHash, ForumImageSize.Small);

                AssertImageShape(forumImageByHash);
            });
    }

    private static void AssertImageShape(ForumImage image)
    {
        Assert.IsNotNull(image);
        Assert.IsFalse(image.IsEmpty, "Expected the image probe to resolve a non-empty image payload.");
        Assert.IsPositive(image.Data.Length);
        Assert.IsPositive(image.Width);
        Assert.IsPositive(image.Height);
    }

    private static string RequireTargetPortrait(OnlineExecutionScope scope, string operationName)
    {
        if (!string.IsNullOrWhiteSpace(scope.Safe.Assets.TargetPortrait))
            return scope.Safe.Assets.TargetPortrait;

        Assert.Inconclusive(
            $"Skipping {operationName}: forum media coverage requires a dedicated portrait asset. Set {OnlineTestEnvironmentVariables.SafeAssetsTargetPortrait} before running this scenario.");
        return string.Empty;
    }

    private static string RequireForumImageUrl(OnlineExecutionScope scope, string operationName)
    {
        if (!string.IsNullOrWhiteSpace(scope.Safe.Assets.ForumImageUrl))
            return scope.Safe.Assets.ForumImageUrl;

        Assert.Inconclusive(
            $"Skipping {operationName}: forum media coverage requires a dedicated image url fixture. Set {OnlineTestEnvironmentVariables.SafeAssetsForumImageUrl} instead of discovering image probes through thread or post reads.");
        return string.Empty;
    }

    private static string RequireForumImageHash(OnlineExecutionScope scope, string operationName)
    {
        if (!string.IsNullOrWhiteSpace(scope.Safe.Assets.ForumImageHash))
            return scope.Safe.Assets.ForumImageHash;

        Assert.Inconclusive(
            $"Skipping {operationName}: forum media hash coverage requires a dedicated image hash fixture. Set {OnlineTestEnvironmentVariables.SafeAssetsForumImageHash} instead of discovering hash probes through thread or post reads.");
        return string.Empty;
    }
}
