#nullable enable
using System;
using AioTieba4DotNet.Tests.Platform.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Platform.Execution;

public static class OnlineRunPolicy
{
    public static OnlineTestEnvironment Load(string? enabled, Func<OnlineTestEnvironment> load)
    {
        if (enabled != "1")
            Assert.Inconclusive("Set TIEBA_ONLINE_ENABLED=1 for this process to run online tests.");

        return load();
    }
}
