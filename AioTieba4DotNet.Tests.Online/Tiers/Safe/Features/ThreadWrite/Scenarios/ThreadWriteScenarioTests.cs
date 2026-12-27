#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Models.Threads;
using AioTieba4DotNet.Tests.Platform.Configuration;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Tests.Platform.Execution;
using JetBrains.Annotations;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Online.Tiers.Safe.Features.ThreadWrite.Scenarios;

[TestClass]
[TestCategory(OnlineTestFeatureCategories.ThreadWrite)]
[TestCategory(OnlineTestTierCategories.Safe)]
[TestSubject(typeof(TiebaClient))]
public sealed class ThreadWriteScenarioTests : OnlineSafeExecutionTestBase
{
    private const int ReplyLookupPageSize = 30;
    private const int ReplyLookupHeadPages = 5;
    private const int ReplyLookupTailPages = 3;
    private const int PostLookupAttempts = 6;
    private static readonly TimeSpan PostLookupDelay = TimeSpan.FromSeconds(2);

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ThreadsAddPostAsync)]
    public Task AddPostAsyncDedicatedRootThreadCreatesDisposableReplyAndPublishesCompensationAudit()
    {
        return ExecuteDisposableReplyAsync(
            nameof(AddPostAsyncDedicatedRootThreadCreatesDisposableReplyAndPublishesCompensationAudit),
            deleteDirectly: false);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ThreadsAgreeAsync)]
    public Task AgreeAsyncDedicatedRootThreadRootPostUsesCompensationAudit()
    {
        return ExecuteReactionAsync(
            nameof(AgreeAsyncDedicatedRootThreadRootPostUsesCompensationAudit),
            disagree: false, undoDirectly: false);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ThreadsUnagreeAsync)]
    public Task UnagreeAsyncDedicatedRootThreadRootPostRestoresSetupAgreeAndPublishesCompensationAudit()
    {
        return ExecuteReactionAsync(
            nameof(UnagreeAsyncDedicatedRootThreadRootPostRestoresSetupAgreeAndPublishesCompensationAudit),
            disagree: false, undoDirectly: true);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ThreadsDisagreeAsync)]
    public Task DisagreeAsyncDedicatedRootThreadRootPostUsesCompensationAudit()
    {
        return ExecuteReactionAsync(
            nameof(DisagreeAsyncDedicatedRootThreadRootPostUsesCompensationAudit),
            disagree: true, undoDirectly: false);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ThreadsUndisagreeAsync)]
    public Task UndisagreeAsyncDedicatedRootThreadRootPostRestoresSetupDisagreeAndPublishesCompensationAudit()
    {
        return ExecuteReactionAsync(
            nameof(UndisagreeAsyncDedicatedRootThreadRootPostRestoresSetupDisagreeAndPublishesCompensationAudit),
            disagree: true, undoDirectly: true);
    }

    [TestMethod]
    [TestCategory(OnlineTestApiCategories.ThreadsDelPostAsync)]
    public Task DelPostAsyncDedicatedRootThreadDeletesDisposableReplyAndPublishesCompensationAudit()
    {
        return ExecuteDisposableReplyAsync(
            nameof(DelPostAsyncDedicatedRootThreadDeletesDisposableReplyAndPublishesCompensationAudit),
            deleteDirectly: true);
    }

    private Task ExecuteReactionAsync(string operationName, bool disagree, bool undoDirectly)
    {
        return ExecuteSafeAsync(
            operationName,
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var (forumName, threadId, rootPostId) = ResolveDisposableRootThread(scope, operationName);
                var self = await client.Users.GetSelfInfoAsync();
                var posts = await client.Threads.GetPostsAsync(threadId);
                var root = posts.Objs.FirstOrDefault(post => post.Pid == rootPostId && post.Floor == 1);

                // The model exposes aggregate counts only. Use a dedicated, initially neutral root post.
                if (self.UserId <= 0 || posts.Thread.Tid != threadId || posts.Forum.Fname != forumName
                    || root is null || root.AuthorId != self.UserId || root.Agree != 0 || root.Disagree != 0)
                {
                    Assert.Inconclusive(
                        $"Skipping {operationName}: the configured forum and thread must contain a dedicated root post owned by the safe account with no reactions.");
                }

                var applied = disagree
                    ? await client.Threads.DisagreeAsync(threadId, rootPostId)
                    : await client.Threads.AgreeAsync(threadId, rootPostId);
                if (!applied)
                    Assert.Inconclusive($"Skipping {operationName}: the dedicated root post did not accept the temporary reaction.");

                var artifactId = $"{threadId}:{rootPostId}";
                var artifactType = disagree ? "post-disagree" : "post-agree";
                var outcome = disagree ? "post disagree reverted" : "post unagreed";
                var artifact = cleanup.RecordMutatedArtifact(
                    OnlineTestFeatureCategories.ThreadWrite, artifactType, artifactId, "temporary root post reaction");
                var undone = false;
                cleanup.Register(artifact, "undo temporary root post reaction", outcome, async cancellationToken =>
                {
                    if (!undone && !await UndoAsync(cancellationToken))
                        throw new InvalidOperationException($"Failed to undo {artifactType} on {artifactId}.");
                });

                if (undoDirectly)
                {
                    undone = await UndoAsync(CancellationToken.None);
                    Assert.IsTrue(undone, "Expected to undo the reaction created by this test.");
                }

                await cleanup.ExecuteAsync();
                AssertReplyAudit(scope, artifactId, outcome, artifactType);

                Task<bool> UndoAsync(CancellationToken cancellationToken) => disagree
                    ? client.Threads.UndisagreeAsync(threadId, rootPostId, cancellationToken: cancellationToken)
                    : client.Threads.UnagreeAsync(threadId, rootPostId, cancellationToken: cancellationToken);
            },
            OnlineExecutionCapability.Authenticated);
    }

    private Task ExecuteDisposableReplyAsync(string operationName, bool deleteDirectly)
    {
        return ExecuteSafeAsync(
            operationName,
            async scope =>
            {
                using var client = CreateClient(scope);
                await using var cleanup = scope.Compensation;
                var context = ResolveDisposableRootThread(scope, operationName);
                var authorId = (await client.Users.GetSelfInfoAsync()).UserId;
                if (authorId <= 0)
                    Assert.Inconclusive($"Skipping {operationName}: cannot identify the author of the disposable reply.");

                var marker = CreateReplyMarker();
                var added = await client.Threads.AddPostAsync(context.ForumName, context.ThreadId, marker);
                Assert.IsTrue(added, "Expected the dedicated root thread to accept a disposable reply.");

                // AddPostAsync returns no PID. Register the marker before any lookup can fail.
                var artifact = cleanup.RecordCreatedArtifact(
                    OnlineTestFeatureCategories.ThreadWrite, "post", marker, $"disposable reply in {context.ThreadId}");
                Post? reply = null;
                var deleted = false;
                cleanup.Register(artifact, "delete disposable thread-write reply", "reply deleted", async cancellationToken =>
                {
                    reply ??= await WaitForDisposableReplyAsync(client, context, authorId, marker, shouldExist: true);
                    if (reply is null)
                        throw new InvalidOperationException($"Cannot locate disposable reply '{marker}' in thread {context.ThreadId}.");

                    if (!deleted && !await client.Threads.DelPostAsync(context.ForumName, context.ThreadId, reply.Pid, cancellationToken))
                        throw new InvalidOperationException($"Failed to delete disposable reply {reply.Pid} from thread {context.ThreadId}.");

                    var remaining = await WaitForDisposableReplyAsync(client, context, authorId, marker, shouldExist: false);
                    Assert.IsNull(remaining, "Expected the disposable reply to be deleted once compensation completed.");
                });

                reply = await WaitForDisposableReplyAsync(client, context, authorId, marker, shouldExist: true);
                Assert.IsNotNull(reply, "Expected the disposable reply to become visible after creation.");
                Assert.AreEqual(context.ThreadId, reply.Tid);
                Assert.AreEqual(marker, reply.Content.Text);
                if (deleteDirectly)
                {
                    deleted = await client.Threads.DelPostAsync(context.ForumName, context.ThreadId, reply.Pid);
                    Assert.IsTrue(deleted, "Expected to delete this test's disposable reply.");
                }

                await cleanup.ExecuteAsync();
                AssertReplyAudit(scope, marker, "reply deleted", "post");
            },
            OnlineExecutionCapability.Authenticated);
    }

    private static TiebaClient CreateClient(OnlineExecutionScope scope)
    {
        var options = new TiebaOptions
        {
            Bduss = scope.Safe.Account.IsConfigured ? scope.Safe.Account.Bduss : null,
            Stoken = scope.Safe.Account.IsConfigured ? scope.Safe.Account.Stoken : null,
            TransportMode = TiebaTransportMode.Http
        };

        return new TiebaClient(options);
    }

    private static void AssertReplyAudit(
        OnlineExecutionScope scope,
        string artifactId,
        string expectedOutcome,
        string expectedArtifactType)
    {
        var audit = scope.Compensation.GetLastAudit();
        Assert.IsNotNull(audit);
        Assert.IsTrue(audit.Succeeded, "Expected the ThreadWrite scenario to reconcile its temporary changes.");
        Assert.HasCount(1, audit.RecordedArtifacts);
        Assert.HasCount(1, audit.CompensationResults);
        Assert.IsEmpty(audit.UnreconciledArtifacts);
        Assert.AreEqual(artifactId, audit.RecordedArtifacts[0].ArtifactId);
        Assert.AreEqual(expectedArtifactType, audit.RecordedArtifacts[0].ArtifactType);
        Assert.AreEqual(expectedOutcome, audit.CompensationResults[0].CompensationOutcome);
        var auditDisplay = string.Join(global::System.Environment.NewLine, audit.ToDisplayLines());
        Assert.Contains(artifactId, auditDisplay);
        Assert.Contains("unreconciled: none", auditDisplay);
    }

    private static DisposableRootThreadContext ResolveDisposableRootThread(
        OnlineExecutionScope scope,
        string operationName)
    {
        if (scope.Safe.Assets.OwnedThreadId is not > 0)
        {
            Assert.Inconclusive(
                $"Skipping {operationName}: safe thread-write execution requires a dedicated root thread. Set {OnlineTestEnvironmentVariables.SafeAssetsOwnedThreadId} to a disposable root thread for the safe account.");
        }

        if (scope.Safe.Assets.OwnedRootPostId is not > 0)
        {
            Assert.Inconclusive(
                $"Skipping {operationName}: safe thread-write root-post coverage requires a dedicated owned root post id. Set {OnlineTestEnvironmentVariables.SafeAssetsOwnedRootPostId} to the owned first post in that thread.");
        }

        if (string.IsNullOrWhiteSpace(scope.Safe.Assets.ForumName))
        {
            Assert.Inconclusive(
                $"Skipping {operationName}: safe thread-write mutations require the canonical dedicated forum name. Set {OnlineTestEnvironmentVariables.SafeAssetsForumName} so thread-write calls can target the disposable root thread without forum discovery reads.");
        }

        return new DisposableRootThreadContext(
            scope.Safe.Assets.ForumName,
            scope.Safe.Assets.OwnedThreadId!.Value,
            scope.Safe.Assets.OwnedRootPostId!.Value);
    }

    private static async Task<Post?> WaitForDisposableReplyAsync(
        TiebaClient client,
        DisposableRootThreadContext context,
        long authorId,
        string replyMarker,
        bool shouldExist)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(replyMarker);

        for (var attempt = 1; ; attempt++)
        {
            var match = await FindDisposableReplyOnceAsync(client, context, authorId, replyMarker);
            if ((match is not null) == shouldExist || attempt >= PostLookupAttempts)
                return match;

            await Task.Delay(PostLookupDelay);
        }
    }

    private static async Task<Post?> FindDisposableReplyOnceAsync(
        TiebaClient client,
        DisposableRootThreadContext context,
        long authorId,
        string replyMarker)
    {
        var recentPosts = await client.Threads.GetPostsAsync(context.ThreadId, 1, ReplyLookupPageSize, PostSortType.Desc);
        var recentMatch = FindReplyByMarker(recentPosts);
        if (recentMatch is not null)
            return recentMatch;

        var headPageLimit = Math.Min(Math.Max(recentPosts.Page.TotalPage, 1), ReplyLookupHeadPages);
        for (var page = 2; page <= headPageLimit; page++)
        {
            var headPage = await client.Threads.GetPostsAsync(context.ThreadId, page, ReplyLookupPageSize, PostSortType.Desc);
            var headMatch = FindReplyByMarker(headPage);
            if (headMatch is not null)
                return headMatch;
        }

        var tailPageStart = Math.Max(1, recentPosts.Page.TotalPage - ReplyLookupTailPages + 1);
        for (var page = tailPageStart; page <= recentPosts.Page.TotalPage; page++)
        {
            if (page <= headPageLimit)
                continue;

            var tailPage = await client.Threads.GetPostsAsync(context.ThreadId, page, ReplyLookupPageSize, PostSortType.Asc);
            var tailMatch = FindReplyByMarker(tailPage);
            if (tailMatch is not null)
                return tailMatch;
        }

        return null;

        Post? FindReplyByMarker(Posts posts) => posts.Objs.SingleOrDefault(post =>
            post.Tid == context.ThreadId && post.Pid > 0 && post.Pid != context.RootPostId
            && post.AuthorId == authorId && post.Content.Text == replyMarker);
    }

    private static string CreateReplyMarker()
    {
        return $"safethreadwrite{DateTimeOffset.UtcNow:yyyyMMddHHmmss}{Guid.NewGuid():N}";
    }

    private sealed record DisposableRootThreadContext(string ForumName, long ThreadId, long RootPostId);
}
