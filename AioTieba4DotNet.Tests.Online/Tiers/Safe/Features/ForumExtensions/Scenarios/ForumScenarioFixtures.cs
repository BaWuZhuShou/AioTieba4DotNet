#nullable enable
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Tests.Platform.Configuration;
using AioTieba4DotNet.Tests.Platform.Execution;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Online.Tiers.Safe.Features.ForumExtensions.Scenarios;

internal static class ForumScenarioFixtures
{
    internal const int DislikeListingPageSize = 20;

    internal static TiebaClient CreateClient(OnlineExecutionScope scope)
    {
        var options = new TiebaOptions
        {
            Bduss = scope.Safe.Account.IsConfigured ? scope.Safe.Account.Bduss : null,
            Stoken = scope.Safe.Account.IsConfigured ? scope.Safe.Account.Stoken : null,
            TransportMode = TiebaTransportMode.Http
        };

        return new TiebaClient(options);
    }

    internal static DedicatedForumFixture RequireDedicatedForumFixture(
        OnlineExecutionScope scope,
        string operationName)
    {
        var forumSelector = !string.IsNullOrWhiteSpace(scope.Safe.Assets.ForumQuery)
            ? scope.Safe.Assets.ForumQuery
            : scope.Safe.Assets.ForumName;

        if (string.IsNullOrWhiteSpace(forumSelector))
        {
            Assert.Inconclusive(
                $"Skipping {operationName}: forum-extension coverage requires an explicit dedicated safe forum asset. Set {OnlineTestEnvironmentVariables.SafeAssetsForumQuery} or {OnlineTestEnvironmentVariables.SafeAssetsForumName} instead of relying on a public fallback.");
        }

        return new DedicatedForumFixture(
            forumSelector,
            TryResolveCanonicalForumName(scope.Safe.Assets.ForumName),
            scope.Safe.Assets.ForumId is > 0 ? (ulong)scope.Safe.Assets.ForumId.Value : null);
    }

    internal static string RequireDedicatedForumName(OnlineExecutionScope scope, string operationName)
    {
        if (TryResolveCanonicalForumName(scope.Safe.Assets.ForumName) is { } forumName)
            return forumName;

        Assert.Inconclusive(
            $"Skipping {operationName}: this forum-extensions path requires a canonical dedicated forum name. Set {OnlineTestEnvironmentVariables.SafeAssetsForumName} to the forum display name rather than a numeric selector before running the scenario.");
        return string.Empty;
    }

    internal static ulong RequireDedicatedForumId(OnlineExecutionScope scope, string operationName)
    {
        if (scope.Safe.Assets.ForumId is > 0)
            return (ulong)scope.Safe.Assets.ForumId.Value;

        Assert.Inconclusive(
            $"Skipping {operationName}: this forum-extensions fid-overload path requires a dedicated numeric forum id. Set {OnlineTestEnvironmentVariables.SafeAssetsForumId} before running the scenario.");
        return default;
    }

    private static string? TryResolveCanonicalForumName(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return null;

        return ulong.TryParse(candidate, out _)
            ? null
            : candidate;
    }

    internal static string GetForumDisplayName(DedicatedForumFixture fixture)
    {
        return !string.IsNullOrWhiteSpace(fixture.ForumName)
            ? fixture.ForumName
            : fixture.ForumSelector;
    }

    internal sealed record DedicatedForumFixture(string ForumSelector, string? ForumName, ulong? ForumId);
}
