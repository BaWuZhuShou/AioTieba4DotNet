#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Internal.Mapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Client;

[TestClass]
public sealed class OptionsAndDiagnosticsTests
{
    [TestMethod]
    public void TimeoutAndIndividualSettingsStayInSyncAndNullRestoresDefaults()
    {
        var settings = new TimeoutConfig { RequestTimeout = TimeSpan.FromSeconds(2), MaxReadRetryAttempts = 3 };
        var options = new TiebaOptions { Timeout = settings };
        Assert.AreEqual(TimeSpan.FromSeconds(2), options.RequestTimeout);
        Assert.AreEqual(3, options.MaxReadRetryAttempts);

        options.RequestTimeout = Timeout.InfiniteTimeSpan;
        Assert.AreEqual(3, options.Timeout.MaxReadRetryAttempts);
        options.MaxReadRetryAttempts = 4;
        Assert.AreEqual(Timeout.InfiniteTimeSpan, options.Timeout.RequestTimeout);
        Assert.AreEqual(4, options.Timeout.MaxReadRetryAttempts);
        Assert.IsTrue(new TiebaOptionsValidationService().Validate(Options.DefaultName, options).Succeeded);

        options.Timeout = null!;
        Assert.AreEqual(TimeSpan.FromSeconds(30), options.RequestTimeout);
        Assert.AreEqual(0, options.MaxReadRetryAttempts);
    }

    [TestMethod]
    public void ValidationReportsAllErrorsForUnnamedOptionsAndSkipsNamedInstances()
    {
        var validator = new TiebaOptionsValidationService();
        var options = new TiebaOptions { Stoken = "orphan", RequestTimeout = TimeSpan.Zero, MaxReadRetryAttempts = -1 };
        foreach (var name in new[] { null, Options.DefaultName })
        {
            var failedValidation = validator.Validate(name, options);
            Assert.IsTrue(failedValidation.Failed);
            var errors = failedValidation.Failures!.ToArray();
            Assert.HasCount(3, errors);
            Assert.Contains("Stoken", errors[0]);
            Assert.Contains("MaxReadRetryAttempts", errors[1]);
            Assert.Contains("RequestTimeout", errors[2]);
        }

        Assert.IsTrue(validator.Validate(" ", options).Skipped);
        Assert.IsTrue(validator.Validate("other", options).Skipped);
        var error = Assert.ThrowsExactly<TiebaConfigurationException>(() =>
            new TiebaClient(new TiebaOptions { RequestTimeout = TimeSpan.FromMilliseconds(-2) }));
        Assert.Contains("RequestTimeout", error.Message);
    }

    [TestMethod]
    public void ReportedVersionMatchesAssemblyWithoutBuildMetadata()
    {
        var info = typeof(TiebaClient).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        Assert.IsNotNull(info);
        var version = VersionInfo.Version;
        Assert.IsFalse(string.IsNullOrWhiteSpace(version));
        Assert.AreEqual(info.InformationalVersion.Split('+')[0], version);
    }

    [TestMethod]
    public void FileProviderRejectsBelowThresholdBeforeFormattingOrWriting()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            using var provider = new TiebaLogging.FileLoggerProvider(path, LogLevel.Warning);
            var logger = provider.CreateLogger("fixture");
            Assert.AreSame(logger, provider.CreateLogger("fixture"));
            Assert.AreNotSame(logger, provider.CreateLogger("other"));
            Assert.IsFalse(logger.IsEnabled(LogLevel.Information));
            logger.Log(LogLevel.Information, default, "filtered", null,
                static (_, _) => throw new AssertFailedException("A filtered message was formatted."));
            Assert.IsFalse(File.Exists(path));

            logger.Log(LogLevel.Warning, default, "included", null, static (message, _) => message);
            Assert.Contains("[Warning] fixture: included", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void FileLoggingReportsCategoryAndExceptionThenRestoresDefaultFactory()
    {
        Assert.AreSame(NullLoggerFactory.Instance, TiebaLogging.Factory);
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            TiebaLogging.EnableFileLog(path, LogLevel.Warning);
            Assert.ThrowsExactly<ArgumentException>(() => TiebaLogging.GetLogger(" "));
            var logger = TiebaLogging.GetLogger("fixture.session");
            var cause = new InvalidOperationException("fixture failure");
            var error = new TiebaUnsupportedOperationException("fixture operation", cause);
            Assert.AreSame(cause, error.InnerException);
            using (logger.BeginScope("fixture scope"))
            {
                logger.Log(LogLevel.Information, default, "filtered", null, static (message, _) => message);
                logger.Log(LogLevel.Warning, default, "operation skipped", error, static (message, _) => message);
            }

            var lines = File.ReadAllLines(path);
            Assert.HasCount(1, lines);
            Assert.Contains("[Warning] fixture.session: operation skipped", lines[0]);
            Assert.Contains("TiebaUnsupportedOperationException: fixture operation", lines[0]);
        }
        finally
        {
            TiebaLogging.Reset();
            File.Delete(path);
        }

        Assert.AreSame(NullLoggerFactory.Instance, TiebaLogging.Factory);
        Assert.IsFalse(TiebaLogging.GetLogger("fixture.session").IsEnabled(LogLevel.Warning));
    }
}
