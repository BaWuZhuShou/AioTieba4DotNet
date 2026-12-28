#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ProtoGenerator;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Generator;

[TestClass]
public sealed class ProtocProcessTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("protoc process ");

    private static string BundledTool
    {
        get
        {
            var manifest = Path.Combine(AppContext.BaseDirectory, "generator-target.txt");
            var targets = File.ReadAllLines(manifest);
            Assert.HasCount(1, targets, manifest);
            var target = targets[0];
            Assert.IsTrue(Path.IsPathFullyQualified(target), manifest);
            Assert.AreEqual("ProtoGenerator.dll", Path.GetFileName(target), manifest);
            Assert.IsTrue(File.Exists(target), target);
            var tool = Path.Combine(Path.GetDirectoryName(target)!, OperatingSystem.IsWindows() ? "protoc.exe" : "protoc");
            Assert.IsTrue(File.Exists(tool), tool);
            return tool;
        }
    }

    [TestCleanup]
    public void DeleteTemporaryProject() => _root.Delete(recursive: true);

    [TestMethod]
    public async Task RealToolWritesOnlyTemporaryOutput()
    {
        var common = _root.CreateSubdirectory("common types");
        var source = _root.CreateSubdirectory("input files");
        var shared = Path.Join(common.FullName, "Shared.proto");
        var input = Path.Join(source.FullName, "Sample.proto");
        File.WriteAllText(shared, """syntax = "proto3"; message Shared {}""");
        File.WriteAllText(input, """syntax = "proto3"; import "Shared.proto"; message Sample { Shared value = 1; }""");
        var target = new ProtoGenerationTarget("input files/Sample.proto", input, source.FullName);

        var result = await new ProtocExecutor().GenerateAsync(BundledTool, common.FullName, target, CancellationToken.None);

        Assert.IsTrue(result.Succeeded, $"{result.FailureReason} {result.StandardError}");
        Assert.IsNull(result.FailureReason);
        Assert.IsEmpty(result.StandardError);
        var generated = Path.Join(source.FullName, "Sample.cs");
        CollectionAssert.AreEquivalent(new[] { input, shared, generated },
            _root.GetFiles("*", SearchOption.AllDirectories).Select(file => file.FullName).ToArray());
        var code = File.ReadAllText(generated);
        Assert.Contains("internal sealed partial class Sample", code);
        Assert.Contains("global::System.Serializable", code);
    }

    [TestMethod]
    public async Task InvalidInputReturnsToolExitCodeAndStandardError()
    {
        var target = CreateTarget();
        File.WriteAllText(target.ProtoFilePath, """syntax = "proto3"; message Broken {""");

        var failure = await new ProtocExecutor().GenerateAsync(BundledTool, _root.FullName, target, CancellationToken.None);

        Assert.IsFalse(failure.Succeeded);
        Assert.AreEqual("protoc exited with code 1.", failure.FailureReason);
        Assert.IsEmpty(failure.StandardOutput);
        Assert.Contains("Example.proto", failure.StandardError);
        Assert.IsEmpty(_root.GetFiles("*.cs"));
    }

    [TestMethod]
    public async Task MissingExecutableReportsFailureWithoutSearchingPath()
    {
        var missing = Path.Combine(_root.FullName, "missing tool");
        var failure = await new ProtocExecutor().GenerateAsync(missing, _root.FullName, CreateTarget(), CancellationToken.None);

        Assert.IsFalse(failure.Succeeded);
        Assert.IsFalse(string.IsNullOrWhiteSpace(failure.FailureReason));
        Assert.Contains(missing, failure.FailureReason);
        Assert.IsEmpty(failure.StandardOutput);
        Assert.IsEmpty(failure.StandardError);
    }

    [TestMethod]
    public async Task ProcessStartFailureIsReported()
    {
        var tool = Path.Join(_root.FullName, "protoc");
        File.WriteAllText(tool, "");
        var executor = new ProtocExecutor(_ => false);
        var failure = await executor.GenerateAsync(tool, _root.FullName, CreateTarget(), CancellationToken.None);

        Assert.IsFalse(failure.Succeeded);
        Assert.IsFalse(string.IsNullOrWhiteSpace(failure.FailureReason));
        Assert.Contains("无法启动 protoc", failure.FailureReason);
        Assert.IsEmpty(failure.StandardOutput);
        Assert.IsEmpty(failure.StandardError);

        File.WriteAllText(Path.Join(_root.FullName, "AioTieba4DotNet.sln"), "");
        var api = _root.CreateSubdirectory(Path.Join("AioTieba4DotNet", "Api"));
        File.WriteAllText(Path.Join(api.FullName, "Example.proto"), "");
        using var output = new StringWriter();

        var exitCode = await ProtoGeneratorApp.RunAsync(_root.FullName, output, executor);

        Assert.AreEqual(1, exitCode);
        Assert.Contains("异常: 无法启动 protoc", output.ToString());
        Assert.Contains("失败: AioTieba4DotNet/Api/Example.proto", output.ToString());
        Assert.IsEmpty(api.GetFiles("*.cs"));
    }

    [TestMethod]
    public async Task StartExceptionsPreserveTheDiagnostic()
    {
        Exception[] causes =
        [
            new ObjectDisposedException("process"),
            new NotSupportedException("unsupported platform"),
            new InvalidOperationException("invalid start"),
            new IOException("unreadable executable"),
            new UnauthorizedAccessException("access denied")
        ];
        var tool = Path.Join(_root.FullName, "unused");
        foreach (var cause in causes)
        {
            var executor = new ProtocExecutor(_ => throw cause);
            var result = await executor.GenerateAsync(tool, _root.FullName, CreateTarget(), CancellationToken.None);

            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(cause.Message, result.FailureReason);
            Assert.IsEmpty(result.StandardOutput);
            Assert.IsEmpty(result.StandardError);
        }
    }

    [TestMethod]
    public async Task SuccessfulProcessCapturesBundledToolVersionOnStandardOutput()
    {
        var executor = new ProtocExecutor(process =>
        {
            process.StartInfo.ArgumentList.Clear();
            process.StartInfo.ArgumentList.Add("--version");
            return process.Start();
        });

        var result = await executor.GenerateAsync(BundledTool, _root.FullName, CreateTarget(), CancellationToken.None);

        Assert.IsTrue(result.Succeeded, result.FailureReason);
        Assert.AreEqual("libprotoc 37.1", result.StandardOutput.TrimEnd());
        Assert.IsEmpty(result.StandardError);
    }

    [TestMethod]
    public async Task CancellationWhileWaitingForExitPropagatesOriginalToken()
    {
        using var cancellation = new CancellationTokenSource();
        Process? child = null;
        StreamWriter? input = null;
        var executor = new ProtocExecutor(process =>
        {
            // --decode_raw 在读取到 EOF 前不会正常退出。由测试持有输入，取消后再关闭。
            process.StartInfo.ArgumentList.Clear();
            process.StartInfo.ArgumentList.Add("--decode_raw");
            process.StartInfo.RedirectStandardInput = true;
            if (!process.Start()) return false;
            input = process.StandardInput;
            child = Process.GetProcessById(process.Id);
            return true;
        });

        try
        {
            var pending = executor.GenerateAsync(BundledTool, _root.FullName, CreateTarget(), cancellation.Token);
            Assert.IsNotNull(child);
            Assert.IsFalse(child.HasExited);
            Assert.IsFalse(pending.IsCompleted);
            cancellation.Cancel();
            var error = await Assert.ThrowsAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.AreEqual(cancellation.Token, error.CancellationToken);
            Assert.IsTrue(pending.IsCanceled);
        }
        finally
        {
            input?.Dispose();
            using (child)
            {
                if (child is not null) await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
    }

    private ProtoGenerationTarget CreateTarget() =>
        new("Example.proto", Path.Join(_root.FullName, "Example.proto"), _root.FullName);
}
