#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Models;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Protocols;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Forums;

[TestClass]
public sealed class ForumDefaultContractTests
{
    [TestMethod]
    public void DefaultForumMethodsRejectSynchronously()
    {
        const string image = "https://example.invalid/a";
        IForumProtocol defaults = new RequiredMethodsOnly();

        // 只检查调用本身。返回失败的 Task 也意味着拒绝得太晚。
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetCidAsync("sample"); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetCidAsync(17UL); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetImageBytesAsync(image); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetImageAsync(image); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetImageByHashAsync("abc"); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetPortraitAsync("portrait"); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.SearchExactAsync("sample", "word", 1, 10); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.SearchExactAsync(17UL, "word", 1, 10); });
        Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = defaults.GetLastReplyersAsync("sample", 1, 10, ThreadSortType.Reply, false);
        });
        Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = defaults.GetLastReplyersAsync(17UL, 1, 10, ThreadSortType.Reply, false);
        });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetMemberUsersAsync("sample", 1); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetMemberUsersAsync(17UL, 1); });
        Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = defaults.GetRankForumsAsync("sample", 1, ForumRankType.Weekly);
        });
        Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = defaults.GetRankForumsAsync(17UL, 1, ForumRankType.Weekly);
        });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetRoomListByFidAsync(17UL); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetRecomStatusAsync("sample"); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetRecomStatusAsync(17UL); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetSquareForumsAsync("category", 1, 10); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetStatisticsAsync("sample"); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetStatisticsAsync(17UL); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetForumLevelAsync("sample"); });
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetForumLevelAsync(17UL); });
    }

    // 若默认实现调用了必需成员，应得到另一种异常，不能误判为默认拒绝。
    private sealed class RequiredMethodsOnly : IForumProtocol
    {
        public Task<ulong> GetFidAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<string> GetFnameAsync(ulong fid, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<ForumDetail> GetDetailAsync(ulong fid, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<ForumDetail> GetDetailAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> FollowAsync(ulong fid, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> FollowAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> UnfollowAsync(ulong fid, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> UnfollowAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> SignAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> SignForumsAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> SignGrowthAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<Forum> GetForumAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<FollowForums> GetFollowForumsAsync(long userId, int pn, int rn, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<SelfFollowForums> GetSelfFollowForumsAsync(int pn, int rn, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<SelfFollowForumsV1> GetSelfFollowForumsV1Async(int pn, int rn, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> DislikeAsync(ulong fid, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> DislikeAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> UndislikeAsync(ulong fid, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<bool> UndislikeAsync(string fname, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
        public Task<DislikeForums> GetDislikeForumsAsync(int pn, int rn, CancellationToken cancellationToken)
            => throw new InvalidOperationException();
    }
}
