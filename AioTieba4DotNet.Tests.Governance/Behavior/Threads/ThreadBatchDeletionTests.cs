#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Tests.Governance.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static AioTieba4DotNet.Tests.Governance.Contracts.ForumLookupTestTransport;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Threads;

[TestClass]
public sealed class ThreadBatchDeletionTests
{
    private const string ThreadsPath = "/c/c/bawu/multiDelThread";
    private const string PostsPath = "/c/c/bawu/multiDelPost";

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task ValidBatchAuthenticatesBeforeLookupAndPreservesIds(bool posts, bool block)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var path = posts ? PostsPath : ThreadsPath;
        long[] ids = block ? [9, 7, 9, .. Enumerable.Range(1, 27).Select(i => (long)i)] : [15];
        var expectedIds = block ? "9,7,9,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27" : "15";
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid("sample", 101);
        transport.ExpectJson(path, SuccessBody, fields =>
        {
            Assert.AreEqual("fixture-tbs", fields["tbs"]);
            Assert.AreEqual("101", fields["forum_id"]);
            Assert.AreEqual(expectedIds, fields[posts ? "post_ids" : "thread_ids"]);
            Assert.AreEqual(block ? "2" : "1", fields["type"]);
            if (posts)
                Assert.AreEqual("202", fields["thread_id"]);
        });

        Assert.IsTrue(await DeleteAsync(client.Threads, posts, ids, block));
        Assert.AreEqual(101UL, await client.Forums.GetFidAsync("sample"));
        transport.AssertComplete(LoginPath, FidPath, path);
    }

    [TestMethod]
    [DataRow(false, "DelThreadsAsync")]
    [DataRow(true, "DelPostsAsync")]
    public async Task MissingAuthenticationStopsBeforeLookup(bool posts, string operation)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient();

        var error = await Assert.ThrowsExactlyAsync<TiebaAuthenticationException>(
            () => DeleteAsync(client.Threads, posts, [1]));
        Assert.Contains(operation, error.Message);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FailedLoginStopsBeforeLookup(bool posts)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, """{"error_code":403,"error_msg":"denied"}""");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => DeleteAsync(client.Threads, posts, [1]));
        Assert.AreEqual(403, error.Code);
        transport.AssertComplete(LoginPath);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FailedIdentityLookupStopsBeforeDeletion(bool posts)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectJson(FidPath, """{"no":403,"error":"denied"}""");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => DeleteAsync(client.Threads, posts, [1]));

        Assert.AreEqual(403, error.Code);
        transport.AssertComplete(LoginPath, FidPath);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RejectedWritePreservesServerErrorWithoutRetry(bool posts)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var path = posts ? PostsPath : ThreadsPath;
        transport.ExpectJson(LoginPath, LoginBody);
        transport.ExpectFid("sample", 101);
        transport.ExpectJson(path, """{"error_code":402,"error_msg":"rejected"}""");

        var error = await Assert.ThrowsExactlyAsync<TieBaServerException>(
            () => DeleteAsync(client.Threads, posts, [1]));

        Assert.AreEqual(402, error.Code);
        transport.AssertComplete(LoginPath, FidPath, path);
    }

    [TestMethod]
    [DataRow(false, "tids")]
    [DataRow(true, "pids")]
    public async Task EmptyBatchFailsBeforeAuthentication(bool posts, string parameter)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);

        var task = DeleteAsync(client.Threads, posts, []);
        var error = await Assert.ThrowsExactlyAsync<ArgumentException>(() => task);
        Assert.AreEqual(parameter, error.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task NullBatchPreservesValidationParameter(bool posts)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);

        var error = await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => DeleteAsync(client.Threads, posts, null!));
        Assert.AreEqual("ids", error.ParamName);
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task TooManyThreadsFailsBeforeAuthentication()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);

        var ex = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            client.Threads.DelThreadsAsync("sample", Enumerable.Range(1, 31).Select(i => (long)i).ToArray()));
        Assert.AreEqual("tids", ex.ParamName);
        Assert.AreEqual(31, Assert.IsInstanceOfType<int>(ex.ActualValue));
        transport.AssertComplete();
    }

    [TestMethod]
    public async Task TooManyPostsFailsBeforeCheckingIndividualIds()
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);

        var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => client.Threads.DelPostsAsync("sample", 202, new long[31]));
        Assert.AreEqual("pids", error.ParamName);
        Assert.AreEqual(31, Assert.IsInstanceOfType<int>(error.ActualValue));
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow(false, "tids", 0L)]
    [DataRow(false, "tids", -1L)]
    [DataRow(true, "pids", 0L)]
    [DataRow(true, "pids", -1L)]
    public async Task NonPositiveIdRejectsWholeBatch(bool posts, string parameter, long invalidId)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        long[] ids = [7, invalidId, 3];

        var error = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => DeleteAsync(client.Threads, posts, ids));
        Assert.AreEqual(parameter, error.ParamName);
        Assert.AreSame(ids, error.ActualValue);
        transport.AssertComplete();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CancellationPrecedesValidationAndLogin(bool posts)
    {
        using var transport = new ForumLookupTestTransport();
        using var client = transport.CreateTiebaClient(true);
        var token = new CancellationToken(true);

        var task = DeleteAsync(client.Threads, posts, [], cancellationToken: token);
        var error = await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => task);
        Assert.AreEqual(token, error.CancellationToken);
        Assert.IsTrue(task.IsCanceled);
        transport.AssertComplete();
    }

    private static Task<bool> DeleteAsync(IThreadModule threads, bool posts, IReadOnlyList<long> ids,
        bool block = false, CancellationToken cancellationToken = default) =>
        posts
            ? threads.DelPostsAsync("sample", 202, ids, block, cancellationToken)
            : threads.DelThreadsAsync("sample", ids, block, cancellationToken);
}
