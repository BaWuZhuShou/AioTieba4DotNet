#nullable enable
using System;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using AioTieba4DotNet.Tests.Platform.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Platform.Execution;

public abstract class OnlineExecutionTestBase : IAsyncDisposable
{
    private readonly OnlineTestCompensationScope _compensation = new();
    private OnlineTestEnvironment? _environment;
    private bool _disposed;

    protected OnlineExecutionTestBase() { }

    protected OnlineExecutionTestBase(OnlineTestEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _environment = environment;
    }

    protected OnlineTestEnvironment Environment => _environment
        ?? throw new InvalidOperationException("Online execution has not been initialized.");

    [TestInitialize]
    public void InitializeOnlineExecution()
    {
        _environment = null;
        _environment = OnlineRunPolicy.Load(
            System.Environment.GetEnvironmentVariable("TIEBA_ONLINE_ENABLED"),
            OnlineTestEnvironment.LoadCurrent);
    }

    protected OnlineCompensationAudit? LastCompensationAudit => _compensation.GetLastAudit();

    protected OnlineTestCompensationScope Compensation => _compensation;

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        Exception? compensationException = null;

        try
        {
            await _compensation.DisposeAsync();
        }
        catch (Exception exception)
        {
            compensationException = exception;
        }
        finally
        {
            var compensationAudit = _compensation.GetLastAudit();
            if (compensationAudit is not null)
                foreach (var line in compensationAudit.ToDisplayLines())
                    Console.WriteLine(line);
        }

        _disposed = true;
        GC.SuppressFinalize(this);

        if (compensationException is not null)
            ExceptionDispatchInfo.Capture(compensationException).Throw();
    }
}

public abstract class OnlineSafeExecutionTestBase : OnlineExecutionTestBase
{
    protected OnlineSafeExecutionTestBase() { }

    protected OnlineSafeExecutionTestBase(OnlineTestEnvironment environment) : base(environment) { }

    protected void ExecuteSafe(
        string operationName,
        Action<OnlineExecutionScope> action,
        OnlineExecutionCapability capability = OnlineExecutionCapability.None)
    {
        OnlineExecutionGate.ExecuteSafe(Environment, operationName, action, capability, Compensation);
    }

    protected Task ExecuteSafeAsync(
        string operationName,
        Func<OnlineExecutionScope, Task> action,
        OnlineExecutionCapability capability = OnlineExecutionCapability.None)
    {
        return OnlineExecutionGate.ExecuteSafeAsync(Environment, operationName, action, capability, Compensation);
    }
}

public abstract class OnlineRestrictedExecutionTestBase : OnlineExecutionTestBase
{
    protected void ExecuteRestricted(
        string operationName,
        OnlineExecutionCapability capability,
        Action<OnlineExecutionScope> action)
    {
        OnlineExecutionGate.ExecuteRestricted(Environment, operationName, capability, action, Compensation);
    }

    protected Task ExecuteRestrictedAsync(
        string operationName,
        OnlineExecutionCapability capability,
        Func<OnlineExecutionScope, Task> action)
    {
        return OnlineExecutionGate.ExecuteRestrictedAsync(Environment, operationName, capability, action, Compensation);
    }
}
