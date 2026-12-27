#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
public sealed class ForumRelationScenarioTests : OnlineSafeExecutionTestBase
{
    private const int MutationRetryAttempts = 6;
    private static readonly TimeSpan MutationRetryDelay = TimeSpan.FromSeconds(5);

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsFollowAsync)]
    public Task FollowAsyncDedicatedForumNameUsesCompensationAudit()
    {
        return ExecuteSafeAsync(
            "forum extensions follow by name lifecycle",
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var operationName = nameof(FollowAsyncDedicatedForumNameUsesCompensationAudit);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumName = RequireDedicatedForumName(scope, operationName);
                if ((await client.Forums.GetForumLevelAsync(forumName)).IsLike)
                    Assert.Inconclusive($"Skipping {operationName}: the account already follows this forum.");

                var followedByName = await RunForumMutationOrInconclusiveAsync(
                    () => client.Forums.FollowAsync(forumName),
                    operationName,
                    "the forum follow endpoint is rate-limited in this environment");
                if (!followedByName)
                {
                    Assert.Inconclusive(
                        $"Skipping {operationName}: dedicated forum '{GetForumDisplayName(fixture)}' did not accept the follow mutation. Reconfigure the disposable forum so it starts unfollowed.");
                }

                RegisterForumFollowCompensationByName(scope, client, fixture, forumName, $"temporary follow of dedicated forum '{GetForumDisplayName(fixture)}' via the name overload");

                await cleanup.ExecuteAsync();
                AssertSingleForumAudit(scope, GetForumDisplayName(fixture), "forum unfollowed", "forum-follow");
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsUnfollowAsync)]
    public Task UnfollowAsyncDedicatedForumFidRestoresSetupFollowAndPublishesCompensationAudit()
    {
        return ExecuteSafeAsync(
            "forum extensions unfollow by fid lifecycle",
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var operationName = nameof(UnfollowAsyncDedicatedForumFidRestoresSetupFollowAndPublishesCompensationAudit);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumId = RequireDedicatedForumId(scope, operationName);
                if ((await client.Forums.GetForumLevelAsync(forumId)).IsLike)
                    Assert.Inconclusive($"Skipping {operationName}: the account already follows this forum.");

                var setupFollowed = await RunForumMutationOrInconclusiveAsync(
                    () => client.Forums.FollowAsync(forumId),
                    operationName,
                    "the preparatory forum follow endpoint is rate-limited in this environment");
                if (!setupFollowed)
                {
                    Assert.Inconclusive(
                        $"Skipping {operationName}: dedicated forum '{GetForumDisplayName(fixture)}' did not accept the preparatory follow mutation needed for fid-overload unfollow coverage.");
                }

                RegisterForumFollowCompensationByFid(scope, client, fixture, forumId, $"setup follow of dedicated forum '{GetForumDisplayName(fixture)}' before fid-overload unfollow coverage");

                await cleanup.ExecuteAsync();
                AssertSingleForumAudit(scope, GetForumDisplayName(fixture), "forum unfollowed", "forum-follow");
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsFollowAsync)]
    public Task FollowAsyncDedicatedForumFidUsesCompensationAudit()
    {
        return ExecuteSafeAsync(
            "forum extensions follow by fid lifecycle",
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var operationName = nameof(FollowAsyncDedicatedForumFidUsesCompensationAudit);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumId = RequireDedicatedForumId(scope, operationName);
                if ((await client.Forums.GetForumLevelAsync(forumId)).IsLike)
                    Assert.Inconclusive($"Skipping {operationName}: the account already follows this forum.");

                var followedByFid = await RunForumMutationOrInconclusiveAsync(
                    () => client.Forums.FollowAsync(forumId),
                    operationName,
                    "the forum follow endpoint is rate-limited in this environment");
                if (!followedByFid)
                {
                    Assert.Inconclusive(
                        $"Skipping {operationName}: dedicated forum '{GetForumDisplayName(fixture)}' did not accept the fid-overload follow mutation. Reconfigure the disposable forum so it starts unfollowed.");
                }

                RegisterForumFollowCompensationByFid(scope, client, fixture, forumId, $"temporary follow of dedicated forum '{GetForumDisplayName(fixture)}' via the fid overload");

                await cleanup.ExecuteAsync();
                AssertSingleForumAudit(scope, GetForumDisplayName(fixture), "forum unfollowed", "forum-follow");
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsDislikeAsync)]
    public Task DislikeAsyncDedicatedForumNameUsesCompensationAudit()
    {
        return ExecuteSafeAsync(
            "forum extensions dislike by name lifecycle",
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var operationName = nameof(DislikeAsyncDedicatedForumNameUsesCompensationAudit);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumName = RequireDedicatedForumName(scope, operationName);
                await RequireForumOutsideDislikeListAsync(client, fixture, operationName);
                var dislikedByName = await RunForumMutationOrInconclusiveAsync(
                    () => client.Forums.DislikeAsync(forumName),
                    operationName,
                    "the forum dislike endpoint is rate-limited in this environment");
                if (!dislikedByName)
                {
                    Assert.Inconclusive(
                        $"Skipping {operationName}: dedicated forum '{GetForumDisplayName(fixture)}' did not accept the homepage-dislike mutation. Reconfigure the disposable forum so it starts outside the dislike list.");
                }

                RegisterForumDislikeCompensationByName(scope, client, fixture, forumName, $"temporary homepage dislike of dedicated forum '{GetForumDisplayName(fixture)}' via the name overload");

                await cleanup.ExecuteAsync();
                AssertSingleForumAudit(scope, GetForumDisplayName(fixture), "forum undisliked", "forum-dislike");
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsUndislikeAsync)]
    public Task UndislikeAsyncDedicatedForumFidRestoresSetupDislikeAndPublishesCompensationAudit()
    {
        return ExecuteSafeAsync(
            "forum extensions undislike by fid lifecycle",
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var operationName = nameof(UndislikeAsyncDedicatedForumFidRestoresSetupDislikeAndPublishesCompensationAudit);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumId = RequireDedicatedForumId(scope, operationName);
                await RequireForumOutsideDislikeListAsync(client, fixture, operationName);
                var setupDisliked = await RunForumMutationOrInconclusiveAsync(
                    () => client.Forums.DislikeAsync(forumId),
                    operationName,
                    "the preparatory forum dislike endpoint is rate-limited in this environment");
                if (!setupDisliked)
                    Assert.Inconclusive($"Skipping {operationName}: could not establish the temporary dislike.");

                RegisterForumDislikeCompensationByFid(scope, client, fixture, forumId, $"setup dislike of dedicated forum '{GetForumDisplayName(fixture)}' before fid-overload undislike coverage");

                await cleanup.ExecuteAsync();
                AssertSingleForumAudit(scope, GetForumDisplayName(fixture), "forum undisliked", "forum-dislike");
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsDislikeAsync)]
    public Task DislikeAsyncDedicatedForumFidUsesCompensationAudit()
    {
        return ExecuteSafeAsync(
            "forum extensions dislike by fid lifecycle",
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var operationName = nameof(DislikeAsyncDedicatedForumFidUsesCompensationAudit);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumId = RequireDedicatedForumId(scope, operationName);
                await RequireForumOutsideDislikeListAsync(client, fixture, operationName);
                var dislikedByFid = await RunForumMutationOrInconclusiveAsync(
                    () => client.Forums.DislikeAsync(forumId),
                    operationName,
                    "the forum dislike endpoint is rate-limited in this environment");
                if (!dislikedByFid)
                {
                    Assert.Inconclusive(
                        $"Skipping {operationName}: dedicated forum '{GetForumDisplayName(fixture)}' did not accept the fid-overload homepage-dislike mutation. Reconfigure the disposable forum so it starts outside the dislike list.");
                }

                RegisterForumDislikeCompensationByFid(scope, client, fixture, forumId, $"temporary homepage dislike of dedicated forum '{GetForumDisplayName(fixture)}' via the fid overload");

                await cleanup.ExecuteAsync();
                AssertSingleForumAudit(scope, GetForumDisplayName(fixture), "forum undisliked", "forum-dislike");
            },
            OnlineExecutionCapability.Authenticated);
    }

    private static async Task RequireForumOutsideDislikeListAsync(
        TiebaClient client,
        DedicatedForumFixture fixture,
        string operationName)
    {
        for (var page = 1; page <= 5; page++)
        {
            var forums = await client.Forums.GetDislikeForumsAsync(page, DislikeListingPageSize);
            if (forums.Any(forum => forum.Fid == fixture.ForumId ||
                                    string.Equals(forum.Fname, fixture.ForumName, StringComparison.OrdinalIgnoreCase)))
                Assert.Inconclusive($"Skipping {operationName}: the forum is already on the account's dislike list.");

            if (forums.Page.CurrentPage != page)
                break;
            if (!forums.HasMore)
                return;
        }

        Assert.Inconclusive($"Skipping {operationName}: could not verify the complete dislike list.");
    }

    private static async Task<bool> RunForumMutationOrInconclusiveAsync(
        Func<Task<bool>> action,
        string operationName,
        string reason)
    {
        try
        {
            return await action();
        }
        catch (TieBaServerException exception) when (exception.Code == 1990029)
        {
            Assert.Inconclusive($"Skipping {operationName}: {reason}. {exception.Message}");
            throw;
        }
    }

    private static void AssertSingleForumAudit(
        OnlineExecutionScope scope,
        string forumName,
        string expectedOutcome,
        string expectedArtifactType)
    {
        var audit = scope.Compensation.GetLastAudit();
        Assert.IsNotNull(audit);
        Assert.IsTrue(audit.Succeeded,
            "Expected the ForumExtensions safe scenario to reconcile the dedicated forum mutation.");
        Assert.HasCount(1, audit.RecordedArtifacts);
        Assert.HasCount(1, audit.CompensationResults);
        Assert.IsEmpty(audit.UnreconciledArtifacts);
        Assert.AreEqual(expectedOutcome, audit.CompensationResults[0].CompensationOutcome);
        Assert.AreEqual(expectedArtifactType, audit.RecordedArtifacts[0].ArtifactType);

        var auditDisplay = string.Join(global::System.Environment.NewLine, audit.ToDisplayLines());
        Assert.Contains(forumName, auditDisplay);
        Assert.Contains("unreconciled: none", auditDisplay);
    }

    private static string GetForumArtifactId(DedicatedForumFixture fixture, string fallback)
    {
        return fixture.ForumId is { } forumId
            ? forumId.ToString(CultureInfo.InvariantCulture)
            : fallback;
    }

    private static void RegisterForumDislikeCompensationByName(
        OnlineExecutionScope scope,
        TiebaClient client,
        DedicatedForumFixture fixture,
        string forumName,
        string description)
    {
        var dislikedArtifact = scope.Compensation.RecordMutatedArtifact(
            OnlineTestFeatureCategories.ForumExtensions,
            "forum-dislike",
            GetForumArtifactId(fixture, forumName),
            description);
        scope.Compensation.Register(
            dislikedArtifact,
            "undo dedicated forum dislike by name",
            "forum undisliked",
            cancellationToken => UndislikeByNameAsync(client, forumName, cancellationToken));
    }

    private static void RegisterForumDislikeCompensationByFid(
        OnlineExecutionScope scope,
        TiebaClient client,
        DedicatedForumFixture fixture,
        ulong forumId,
        string description)
    {
        var dislikedArtifact = scope.Compensation.RecordMutatedArtifact(
            OnlineTestFeatureCategories.ForumExtensions,
            "forum-dislike",
            GetForumArtifactId(fixture, forumId.ToString(CultureInfo.InvariantCulture)),
            description);
        scope.Compensation.Register(
            dislikedArtifact,
            "undo dedicated forum dislike by fid",
            "forum undisliked",
            cancellationToken => UndislikeByFidAsync(client, forumId, cancellationToken));
    }

    private static void RegisterForumFollowCompensationByName(
        OnlineExecutionScope scope,
        TiebaClient client,
        DedicatedForumFixture fixture,
        string forumName,
        string description)
    {
        var followedArtifact = scope.Compensation.RecordMutatedArtifact(
            OnlineTestFeatureCategories.ForumExtensions,
            "forum-follow",
            GetForumArtifactId(fixture, forumName),
            description);
        scope.Compensation.Register(
            followedArtifact,
            "undo dedicated forum follow by name",
            "forum unfollowed",
            cancellationToken => UnfollowByNameAsync(client, forumName, cancellationToken));
    }

    private static void RegisterForumFollowCompensationByFid(
        OnlineExecutionScope scope,
        TiebaClient client,
        DedicatedForumFixture fixture,
        ulong forumId,
        string description)
    {
        var followedArtifact = scope.Compensation.RecordMutatedArtifact(
            OnlineTestFeatureCategories.ForumExtensions,
            "forum-follow",
            GetForumArtifactId(fixture, forumId.ToString(CultureInfo.InvariantCulture)),
            description);
        scope.Compensation.Register(
            followedArtifact,
            "undo dedicated forum follow by fid",
            "forum unfollowed",
            cancellationToken => UnfollowByFidAsync(client, forumId, cancellationToken));
    }

    private static async ValueTask UndislikeByNameAsync(
        TiebaClient client,
        string forumName,
        CancellationToken cancellationToken)
    {
        await ExecuteForumMutationWithRetryAsync(
            currentCancellationToken => client.Forums.UndislikeAsync(forumName, currentCancellationToken),
            $"Expected to undo the temporary homepage-dislike mutation for dedicated forum '{forumName}'.",
            cancellationToken);
    }

    private static async ValueTask UndislikeByFidAsync(
        TiebaClient client,
        ulong forumId,
        CancellationToken cancellationToken)
    {
        await ExecuteForumMutationWithRetryAsync(
            currentCancellationToken => client.Forums.UndislikeAsync(forumId, currentCancellationToken),
            $"Expected to undo the temporary homepage-dislike mutation for dedicated forum id '{forumId}'.",
            cancellationToken);
    }

    private static async ValueTask UnfollowByNameAsync(
        TiebaClient client,
        string forumName,
        CancellationToken cancellationToken)
    {
        await ExecuteForumMutationWithRetryAsync(
            currentCancellationToken => client.Forums.UnfollowAsync(forumName, currentCancellationToken),
            $"Expected to undo the temporary safe follow mutation for dedicated forum '{forumName}'.",
            cancellationToken);
    }

    private static async ValueTask UnfollowByFidAsync(
        TiebaClient client,
        ulong forumId,
        CancellationToken cancellationToken)
    {
        await ExecuteForumMutationWithRetryAsync(
            currentCancellationToken => client.Forums.UnfollowAsync(forumId, currentCancellationToken),
            $"Expected to undo the temporary safe follow mutation for dedicated forum id '{forumId}'.",
            cancellationToken);
    }

    private static async ValueTask ExecuteForumMutationWithRetryAsync(
        Func<CancellationToken, Task<bool>> action,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MutationRetryAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var succeeded = await action(cancellationToken);
                if (succeeded)
                    return;

                throw new InvalidOperationException(failureMessage);
            }
            catch (TieBaServerException exception) when (exception.Code == 1990029 && attempt < MutationRetryAttempts - 1)
            {
                await Task.Delay(MutationRetryDelay, cancellationToken);
            }
        }

        throw new InvalidOperationException(failureMessage);
    }
}
