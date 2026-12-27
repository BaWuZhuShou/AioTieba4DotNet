#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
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
public sealed class ForumExtensionsScenarioTests : OnlineSafeExecutionTestBase
{
    private const int SearchProbeLength = 2;

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsSearchExactAsync)]
    public Task SearchExactAsyncStableForumIdReturnsSearchPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions exact-search by-fid sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(SearchExactAsyncStableForumIdReturnsSearchPageShape);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var searches = await client.Forums.SearchExactAsync(forumId, CreateSearchProbeQuery(fixture), 1, 20);

                Assert.IsNotNull(searches);
                Assert.IsNotNull(searches.Page);
                Assert.IsGreaterThanOrEqualTo(0, searches.Page.TotalCount);
                Assert.IsGreaterThanOrEqualTo(0, searches.Page.TotalPage);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsSearchExactAsync)]
    public Task SearchExactAsyncStableForumReturnsSearchPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions exact-search sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(SearchExactAsyncStableForumReturnsSearchPageShape);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var searches = await client.Forums.SearchExactAsync(forumName, CreateSearchProbeQuery(fixture), 1, 20);

                Assert.IsNotNull(searches);
                Assert.IsNotNull(searches.Page);
                Assert.IsGreaterThanOrEqualTo(0, searches.Page.TotalCount);
                Assert.IsGreaterThanOrEqualTo(0, searches.Page.TotalPage);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetLastReplyersAsync)]
    public Task GetLastReplyersAsyncStableForumNameReturnsThreadPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions last-replyers by name sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetLastReplyersAsyncStableForumNameReturnsThreadPageShape);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var threads = await client.Forums.GetLastReplyersAsync(forumName, 1, 20);

                AssertLastReplyersShape(threads, expectedForumName: forumName);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetLastReplyersAsync)]
    public Task GetLastReplyersAsyncStableForumFidReturnsThreadPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions last-replyers by fid sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetLastReplyersAsyncStableForumFidReturnsThreadPageShape);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var threads = await client.Forums.GetLastReplyersAsync(forumId, 1, 20);

                AssertLastReplyersShape(threads, expectedForumId: forumId);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetRankForumsAsync)]
    public Task GetRankForumsAsyncStableForumNameReturnsRankPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions rank read by name",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetRankForumsAsyncStableForumNameReturnsRankPageShape);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var ranks = await client.Forums.GetRankForumsAsync(forumName, 1, ForumRankType.Weekly);

                AssertRankForumsShape(ranks);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetRankForumsAsync)]
    public Task GetRankForumsAsyncStableForumFidReturnsRankPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions rank read by fid",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetRankForumsAsyncStableForumFidReturnsRankPageShape);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var ranks = await client.Forums.GetRankForumsAsync(forumId, 1, ForumRankType.Weekly);

                AssertRankForumsShape(ranks);
            });
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetFollowForumsAsync)]
    public Task GetFollowForumsAsyncDedicatedTargetUserReturnsCollectionShape()
    {
        return ExecuteSafeAsync(
            "forum extensions get-follow-forums sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetFollowForumsAsyncDedicatedTargetUserReturnsCollectionShape);
                EnsureSafeStoken(scope, operationName);
                var targetUserId = RequireTargetUserId(scope, operationName);
                var followForums = await client.Forums.GetFollowForumsAsync(targetUserId, 1, 20);

                Assert.IsNotNull(followForums);
                if (followForums.Count > 0)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(followForums[0].Fname));
                    Assert.IsPositive(followForums[0].Fid);
                }
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetSelfFollowForumsV1Async)]
    public Task GetSelfFollowForumsV1AsyncAuthenticatedAccountReturnsPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions self-follow-v1 sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetSelfFollowForumsV1AsyncAuthenticatedAccountReturnsPageShape);
                EnsureSafeStoken(scope, operationName);
                var selfFollowForumsV1 = await client.Forums.GetSelfFollowForumsV1Async(1, 20);

                Assert.IsNotNull(selfFollowForumsV1);
                Assert.IsNotNull(selfFollowForumsV1.Page);
                Assert.IsGreaterThanOrEqualTo(1, selfFollowForumsV1.Page.CurrentPage);
                Assert.IsGreaterThanOrEqualTo(0, selfFollowForumsV1.Count);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetCidAsync)]
    public Task GetCidAsyncDedicatedForumNameReturnsZero()
    {
        return ExecuteSafeAsync(
            "forum extensions get-cid by name sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetCidAsyncDedicatedForumNameReturnsZero);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var cid = await client.Forums.GetCidAsync(forumName);

                Assert.AreEqual(0, cid);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetCidAsync)]
    public Task GetCidAsyncDedicatedForumFidReturnsZero()
    {
        return ExecuteSafeAsync(
            "forum extensions get-cid by fid sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetCidAsyncDedicatedForumFidReturnsZero);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var cid = await client.Forums.GetCidAsync(forumId);

                Assert.AreEqual(0, cid);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetMemberUsersAsync)]
    public Task GetMemberUsersAsyncDedicatedForumNameReturnsShape()
    {
        return ExecuteSafeAsync(
            "forum extensions member-users by name sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetMemberUsersAsyncDedicatedForumNameReturnsShape);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var memberUsers = await client.Forums.GetMemberUsersAsync(forumName, 1);

                AssertMemberUsersShape(memberUsers);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetMemberUsersAsync)]
    public Task GetMemberUsersAsyncDedicatedForumFidReturnsShape()
    {
        return ExecuteSafeAsync(
            "forum extensions member-users by fid sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetMemberUsersAsyncDedicatedForumFidReturnsShape);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var memberUsers = await client.Forums.GetMemberUsersAsync(forumId, 1);

                AssertMemberUsersShape(memberUsers);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetRecomStatusAsync)]
    public Task GetRecomStatusAsyncDedicatedForumNameReturnsShapeOrExplicitSkip()
    {
        return ExecuteSafeAsync(
            "forum extensions recom-status by name sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetRecomStatusAsyncDedicatedForumNameReturnsShapeOrExplicitSkip);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var recomStatus = await GetRecomStatusOrInconclusiveAsync(() => client.Forums.GetRecomStatusAsync(forumName), fixture, operationName);

                AssertRecomStatusShape(recomStatus);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetRecomStatusAsync)]
    public Task GetRecomStatusAsyncDedicatedForumFidReturnsShapeOrExplicitSkip()
    {
        return ExecuteSafeAsync(
            "forum extensions recom-status by fid sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetRecomStatusAsyncDedicatedForumFidReturnsShapeOrExplicitSkip);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var recomStatus = await GetRecomStatusOrInconclusiveAsync(() => client.Forums.GetRecomStatusAsync(forumId), fixture, operationName);

                AssertRecomStatusShape(recomStatus);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetSquareForumsAsync)]
    public Task GetSquareForumsAsyncDedicatedProbeReturnsPageShape()
    {
        return ExecuteSafeAsync(
            "forum extensions square-forums sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetSquareForumsAsyncDedicatedProbeReturnsPageShape);
                var fixture = RequireDedicatedForumFixture(scope, operationName);
                var squareForumsProbe = await QuerySquareForumsAsync(scope, client, fixture, operationName);

                Assert.IsNotNull(squareForumsProbe.Result);
                Assert.IsNotNull(squareForumsProbe.Result.Page);
                Assert.IsGreaterThanOrEqualTo(0, squareForumsProbe.Result.Page.CurrentPage);
                Assert.IsGreaterThanOrEqualTo(0, squareForumsProbe.Result.Count);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetStatisticsAsync)]
    public Task GetStatisticsAsyncDedicatedForumNameReturnsShape()
    {
        return ExecuteSafeAsync(
            "forum extensions statistics by name sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetStatisticsAsyncDedicatedForumNameReturnsShape);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var statistics = await client.Forums.GetStatisticsAsync(forumName);

                AssertStatisticsShape(statistics);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetStatisticsAsync)]
    public Task GetStatisticsAsyncDedicatedForumFidReturnsShape()
    {
        return ExecuteSafeAsync(
            "forum extensions statistics by fid sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetStatisticsAsyncDedicatedForumFidReturnsShape);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var statistics = await client.Forums.GetStatisticsAsync(forumId);

                AssertStatisticsShape(statistics);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetForumLevelAsync)]
    public Task GetForumLevelAsyncDedicatedForumNameReturnsShape()
    {
        return ExecuteSafeAsync(
            "forum extensions forum-level by name sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetForumLevelAsyncDedicatedForumNameReturnsShape);
                var forumName = RequireDedicatedForumName(scope, operationName);
                var forumLevel = await client.Forums.GetForumLevelAsync(forumName);

                AssertForumLevelShape(forumLevel);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetForumLevelAsync)]
    public Task GetForumLevelAsyncDedicatedForumFidReturnsShape()
    {
        return ExecuteSafeAsync(
            "forum extensions forum-level by fid sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetForumLevelAsyncDedicatedForumFidReturnsShape);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var forumLevel = await client.Forums.GetForumLevelAsync(forumId);

                AssertForumLevelShape(forumLevel);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetRoomListByFidAsync)]
    public Task GetRoomListByFidAsyncDedicatedForumReturnsCollectionShape()
    {
        return ExecuteSafeAsync(
            "forum extensions room-list sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var operationName = nameof(GetRoomListByFidAsyncDedicatedForumReturnsCollectionShape);
                var forumId = RequireDedicatedForumId(scope, operationName);
                var roomList = await client.Forums.GetRoomListByFidAsync(forumId);

                Assert.IsNotNull(roomList);
                Assert.IsGreaterThanOrEqualTo(0, roomList.Count);
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetSelfFollowForumsAsync)]
    public Task GetSelfFollowForumsAsyncAuthenticatedAccountReturnsCollectionShape()
    {
        return ExecuteSafeAsync(
            "forum extensions self-follow sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var follows = await client.Forums.GetSelfFollowForumsAsync(1, 200);

                Assert.IsNotNull(follows);
                if (follows.Count > 0)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(follows[0].Fname));
                    Assert.IsPositive(follows[0].Fid);
                }
            },
            OnlineExecutionCapability.Authenticated);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ForumsGetDislikeForumsAsync)]
    public Task GetDislikeForumsAsyncAuthenticatedAccountReturnsCollectionShape()
    {
        return ExecuteSafeAsync(
            "forum extensions dislike listing sample",
            async scope =>
            {
                using var client = CreateClient(scope);
                var dislikes = await client.Forums.GetDislikeForumsAsync(1, DislikeListingPageSize);

                Assert.IsNotNull(dislikes);
                if (dislikes.Count > 0)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(dislikes[0].Fname));
                    Assert.IsPositive(dislikes[0].Fid);
                }
            },
            OnlineExecutionCapability.Authenticated);
    }

    private static async Task<RecomStatus> GetRecomStatusOrInconclusiveAsync(
        Func<Task<RecomStatus>> action,
        DedicatedForumFixture fixture,
        string operationName)
    {
        try
        {
            return await action();
        }
        catch (TieBaServerException exception) when (exception.Code == 2121024)
        {
            var forumDisplayName = GetForumDisplayName(fixture);
            Assert.Inconclusive(
                $"Skipping {operationName}: the dedicated safe forum '{forumDisplayName}' does not grant manager visibility for recommendation-status reads in this environment. Point {OnlineTestEnvironmentVariables.SafeAssetsForumQuery} or {OnlineTestEnvironmentVariables.SafeAssetsForumName} at a dedicated forum where the safe account has the manager surface required by Forums.GetRecomStatusAsync.");
            throw;
        }
    }

    private static void AssertForumLevelShape(ForumLevelInfo forumLevel)
    {
        Assert.IsNotNull(forumLevel);
        Assert.IsGreaterThanOrEqualTo(0, forumLevel.UserLevel);
        Assert.IsNotNull(forumLevel.LevelName);
    }

    private static void AssertLastReplyersShape(LastReplyers threads, string? expectedForumName = null, ulong? expectedForumId = null)
    {
        Assert.IsNotNull(threads);
        Assert.IsNotNull(threads.Page);
        Assert.IsNotNull(threads.Forum);

        if (expectedForumId is { } forumId)
            Assert.AreEqual((long)forumId, threads.Forum.Fid);

        if (!string.IsNullOrWhiteSpace(expectedForumName))
            Assert.AreEqual(expectedForumName, threads.Forum.Fname);
        else
            Assert.IsFalse(string.IsNullOrWhiteSpace(threads.Forum.Fname));

        Assert.IsGreaterThanOrEqualTo(0, threads.Page.TotalCount);
    }

    private static void AssertMemberUsersShape(MemberUsers memberUsers)
    {
        Assert.IsNotNull(memberUsers);
        Assert.IsNotNull(memberUsers.Page);
        Assert.IsGreaterThanOrEqualTo(1, memberUsers.Page.CurrentPage);
        Assert.IsGreaterThanOrEqualTo(0, memberUsers.Count);

        if (memberUsers.Count > 0)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(memberUsers[0].UserName));
            Assert.IsFalse(string.IsNullOrWhiteSpace(memberUsers[0].Portrait));
            Assert.IsGreaterThanOrEqualTo(0, memberUsers[0].Level);
        }
    }

    private static void AssertRankForumsShape(RankForums ranks)
    {
        Assert.IsNotNull(ranks);
        Assert.IsGreaterThanOrEqualTo(1, ranks.Page.CurrentPage);
        Assert.IsGreaterThanOrEqualTo(1, ranks.Page.TotalPage);
        if (ranks.Count > 0)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(ranks[0].Fname));
            Assert.IsGreaterThanOrEqualTo(0, ranks[0].MemberNum);
        }
    }

    private static void AssertRecomStatusShape(RecomStatus recomStatus)
    {
        Assert.IsNotNull(recomStatus);
        Assert.IsGreaterThanOrEqualTo(0, recomStatus.TotalRecommendNum);
        Assert.IsGreaterThanOrEqualTo(0, recomStatus.UsedRecommendNum);
        Assert.IsGreaterThanOrEqualTo(recomStatus.TotalRecommendNum, recomStatus.UsedRecommendNum);
    }

    private static void AssertStatisticsShape(ForumStatistics statistics)
    {
        Assert.IsNotNull(statistics);
        Assert.IsNotNull(statistics.View);
        Assert.IsNotNull(statistics.Thread);
        Assert.IsNotNull(statistics.NewMember);
        Assert.IsNotNull(statistics.Post);
        Assert.IsNotNull(statistics.SignRatio);
        Assert.IsNotNull(statistics.AvgTime);
        Assert.IsNotNull(statistics.AvgTimes);
        Assert.IsNotNull(statistics.Recommend);
    }

    private static string CreateSearchProbeQuery(DedicatedForumFixture fixture)
    {
        var source = !string.IsNullOrWhiteSpace(fixture.ForumName)
            ? fixture.ForumName
            : fixture.ForumSelector;
        return source.Length > SearchProbeLength
            ? source[..SearchProbeLength]
            : source;
    }

    private static void EnsureSafeStoken(OnlineExecutionScope scope, string operationName)
    {
        if (!scope.Safe.Account.IsConfigured || string.IsNullOrWhiteSpace(scope.Safe.Account.Stoken))
        {
            Assert.Inconclusive(
                $"Skipping {operationName}: this forum-extension read path requires a safe account with STOKEN-backed authenticated access.");
        }
    }

    private static long RequireTargetUserId(OnlineExecutionScope scope, string operationName)
    {
        if (scope.Safe.Assets.TargetUserId is > 0)
            return scope.Safe.Assets.TargetUserId.Value;

        Assert.Inconclusive(
            $"Skipping {operationName}: forum-extension read coverage requires a dedicated target user id. Set {OnlineTestEnvironmentVariables.SafeAssetsTargetUserId} before running this scenario.");
        return default;
    }

    private static async Task<SquareForumsProbe> QuerySquareForumsAsync(
        OnlineExecutionScope scope,
        TiebaClient client,
        DedicatedForumFixture fixture,
        string operationName)
    {
        var probeCandidates = new[]
            {
                fixture.ForumName,
                fixture.ForumSelector,
                scope.Safe.Assets.TargetUserName
            }
            .Where(static candidate => !string.IsNullOrWhiteSpace(candidate))
            .Select(static candidate => candidate!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (probeCandidates.Length == 0)
        {
            Assert.Inconclusive(
                $"Skipping {operationName}: no dedicated safe string probes were available for square-forum coverage. Provide at least one of {OnlineTestEnvironmentVariables.SafeAssetsForumQuery}, {OnlineTestEnvironmentVariables.SafeAssetsForumName}, or {OnlineTestEnvironmentVariables.SafeAssetsTargetUserName}.");
        }

        var failureReasons = new List<string>();
        foreach (var probeCandidate in probeCandidates)
        {
            try
            {
                var squareForums = await client.Forums.GetSquareForumsAsync(probeCandidate, 1, 20);
                return new SquareForumsProbe(probeCandidate, squareForums);
            }
            catch (TieBaServerException ex)
            {
                failureReasons.Add($"'{probeCandidate}': {ex.Message}");
            }
            catch (TiebaTransportException ex)
            {
                failureReasons.Add($"'{probeCandidate}': {ex.Message}");
            }
        }

        Assert.Inconclusive(
            $"Skipping {operationName}: the configured dedicated safe string probes did not map to an accepted square-forum category. Tried {string.Join(", ", failureReasons)}.");
        return default;
    }

    private sealed record SquareForumsProbe(string CategoryName, SquareForums Result);
}
