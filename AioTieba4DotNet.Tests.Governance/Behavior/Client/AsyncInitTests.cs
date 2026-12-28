#nullable enable
using System;
using System.Threading.Tasks;
using AioTieba4DotNet.Internal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Client;

[TestClass]
public sealed class AsyncInitTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task PreloadedNullIsAValueAndCanBeReplaced()
    {
        var state = new AsyncInit<string?>(() => throw new AssertFailedException("预载后不应调用工厂。"));
        Assert.IsFalse(state.IsValueCreated);

        state.SetValue(null);
        Assert.IsTrue(state.IsValueCreated);
        Assert.IsNull(await state.GetAsync().WaitAsync(Timeout));

        state.SetValue("replacement");
        Assert.AreEqual("replacement", await state.GetAsync().WaitAsync(Timeout));
    }

    [TestMethod]
    public async Task ConcurrentReadersWaitForOnePublishedValue()
    {
        var pending = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        var state = new AsyncInit<object>(() =>
        {
            loads++;
            return pending.Task;
        });

        var first = state.GetAsync();
        var second = state.GetAsync();
        Assert.AreEqual(1, loads);
        Assert.IsFalse(first.IsCompleted);
        Assert.IsFalse(second.IsCompleted);
        Assert.IsFalse(state.IsValueCreated);

        var value = new object();
        pending.SetResult(value);
        Assert.AreSame(value, await first.WaitAsync(Timeout));
        Assert.AreSame(value, await second.WaitAsync(Timeout));
        Assert.AreEqual(1, loads);
        Assert.IsTrue(state.IsValueCreated);
    }

    [TestMethod]
    public async Task RetryAfterFactoryFailurePublishesOnlySuccess()
    {
        var value = new object();
        var failure = new InvalidOperationException("fixture failure");
        var firstLoad = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        var state = new AsyncInit<object>(() => ++loads == 1 ? firstLoad.Task : Task.FromResult(value));

        var first = state.GetAsync();
        firstLoad.SetException(failure);
        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first.WaitAsync(Timeout));
        Assert.AreSame(failure, actual);
        var beforeRetry = state.IsValueCreated;
        Assert.IsFalse(beforeRetry);
        Assert.AreSame(value, await state.GetAsync().WaitAsync(Timeout));
        Assert.IsTrue(state.IsValueCreated);
        Assert.AreSame(value, await state.GetAsync().WaitAsync(Timeout));
        Assert.AreEqual(2, loads);
    }
}
