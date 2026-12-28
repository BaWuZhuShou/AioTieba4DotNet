#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Support;

internal static class PausedCancellation
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    internal static async Task RunAsync(CancellationTokenSource caller, Func<Task> whilePaused)
    {
        // 取消回调逆序执行。最后登记的回调先暂停，此时令牌已取消，先前的等待者还没收到通知。
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var registration = caller.Token.Register(() =>
        {
            entered.SetResult();
            if (!resume.Wait(TimeSpan.FromSeconds(30), CancellationToken.None)) throw new TimeoutException();
        });
        var cancellation = caller.CancelAsync();
        try
        {
            await entered.Task.WaitAsync(Timeout, CancellationToken.None);
            Assert.IsTrue(caller.IsCancellationRequested);
            await Task.Run(whilePaused, CancellationToken.None).WaitAsync(Timeout, CancellationToken.None);
            Assert.IsFalse(cancellation.IsCompleted);
        }
        finally
        {
            resume.Set();
            await cancellation.WaitAsync(Timeout, CancellationToken.None);
        }
    }
}
