#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using AioTieba4DotNet.Tests.Platform.Configuration;
using AioTieba4DotNet.Tests.Platform.Execution;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
public sealed class OnlineRunPolicyTests
{
    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("0")]
    [DataRow("true")]
    [DataRow(" 1 ")]
    [DataRow("private-input-marker")]
    public void DisabledNeverLoadsConfiguration(string? value)
    {
        var reads = 0;
        var error = Assert.ThrowsExactly<AssertInconclusiveException>(() =>
            OnlineRunPolicy.Load(value, () =>
            {
                reads++;
                throw new InvalidDataException();
            }));

        Assert.AreEqual(0, reads);
        Assert.Contains("TIEBA_ONLINE_ENABLED=1", error.Message);
        Assert.DoesNotContain("private-input-marker", error.Message);
    }

    [TestMethod]
    public void EnabledLoadsOnce()
    {
        var fixture = SyntheticOnlineEnvironment.Create();
        var reads = 0;
        Assert.AreSame(fixture, OnlineRunPolicy.Load("1", () =>
        {
            reads++;
            return fixture;
        }));
        Assert.AreEqual(1, reads);
    }

    [TestMethod]
    public void UninitializedProbeCannotReadEnvironment()
    {
        var probe = new ExecutionProbe();
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = probe.LoadedEnvironment);
    }

    [TestMethod]
    [DoNotParallelize]
    public void InitializationChecksProcessSwitchEvenWithInjectedEnvironment()
    {
        const string key = "TIEBA_ONLINE_ENABLED";
        var previous = Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key, "0");
            var probe = new ExecutionProbe(SyntheticOnlineEnvironment.Create());
            Assert.ThrowsExactly<AssertInconclusiveException>(probe.InitializeOnlineExecution);
            Assert.ThrowsExactly<InvalidOperationException>(() => _ = probe.LoadedEnvironment);
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, previous);
        }
    }

    private sealed class ExecutionProbe : OnlineSafeExecutionTestBase
    {
        public ExecutionProbe() { }

        public ExecutionProbe(OnlineTestEnvironment environment) : base(environment) { }

        public OnlineTestEnvironment LoadedEnvironment => Environment;
    }
}

internal static class SyntheticOnlineEnvironment
{
    internal static OnlineTestEnvironment Create()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            root.CreateSubdirectory("AioTieba4DotNet.Tests.Platform");
            File.WriteAllText(OnlineTestEnvironmentFiles.GetSafeTemplatePath(root.FullName), """{"safe":{}}""");
            File.WriteAllText(OnlineTestEnvironmentFiles.GetRestrictedTemplatePath(root.FullName), """{"restricted":{}}""");
            return OnlineTestEnvironment.LoadFromRepository(root.FullName, new Dictionary<string, string?>());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
