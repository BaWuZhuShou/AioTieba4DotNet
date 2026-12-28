#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ProtoGenerator;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Generator;

[TestClass]
public sealed class ProtoGenerationTests
{
    private const string FirstProto = "AioTieba4DotNet/Api/Protobuf/A.proto";
    private const string SecondProto = "AioTieba4DotNet/Api/Z/protobuf/B.proto";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("proto generation ");
    private string ApiDirectory => Path.Combine(_root.FullName, "AioTieba4DotNet", "Api");

    [TestCleanup]
    public void DeleteTemporaryProject() => _root.Delete(recursive: true);

    [TestMethod]
    public async Task ContinuesAfterFailureAndReturnsOne()
    {
        CreateProjectWithTargets();
        var executor = new RecordingProtocExecutor(target => target.ProjectRelativePath == FirstProto
            ? new ProtoExecutionResult(false, "", "bad input", null)
            : new ProtoExecutionResult(true, "", "", null));
        using var output = new StringWriter();

        var exitCode = await ProtoGeneratorApp.RunAsync(ApiDirectory, output, executor);

        Assert.AreEqual(1, exitCode);
        CollectionAssert.AreEqual(new[] { FirstProto, SecondProto }, executor.Paths);
        Assert.Contains("bad input", output.ToString());
        Assert.Contains("成功: 1", output.ToString());
        Assert.Contains("失败: 1", output.ToString());
    }

    [TestMethod]
    public async Task FailureReportsTrimmedStreamsAndReasonInOrder()
    {
        CreateProjectWithTargets();
        var executor = new RecordingProtocExecutor(target => target.ProjectRelativePath == FirstProto
            ? new ProtoExecutionResult(false, "partial output \r\n", "bad input\n", "exit 1")
            : new ProtoExecutionResult(false, "  ", "\t", null));
        using var output = new StringWriter();

        var exitCode = await ProtoGeneratorApp.RunAsync(ApiDirectory, output, executor);

        Assert.AreEqual(1, exitCode);
        var lines = output.ToString().Split(Environment.NewLine);
        CollectionAssert.AreEqual(new[]
        {
            "输出: partial output", "错误: bad input", "异常: exit 1", $"❌ 失败: {FirstProto}", $"❌ 失败: {SecondProto}"
        }, lines.Where(line => line.StartsWith("输出:", StringComparison.Ordinal)
                               || line.StartsWith("错误:", StringComparison.Ordinal)
                               || line.StartsWith("异常:", StringComparison.Ordinal)
                               || line.EndsWith(".proto", StringComparison.Ordinal)).ToArray());
        var summaryStart = Array.IndexOf(lines, $"❌ 失败: {SecondProto}") + 1;
        Assert.IsEmpty(lines[summaryStart]);
        Assert.AreEqual("========================================", lines[summaryStart + 1]);
        Assert.Contains("失败: 2", output.ToString());
        Assert.AreEqual("========================================", lines[^3]);
        Assert.IsEmpty(lines[^2]);
        Assert.IsEmpty(lines[^1]);
    }

    [TestMethod]
    public void DiscoveryUsesOrdinalPathsAndKeepsOutputBesideEachInput()
    {
        CreateProjectWithTargets();
        var nested = Directory.CreateDirectory(Path.Join(ApiDirectory, "beta", "proto files"));
        File.WriteAllText(Path.Join(nested.FullName, "C.proto"), "");
        File.WriteAllText(Path.Join(nested.FullName, "ignored.txt"), "");

        var targets = ProtoGenerationPlanner.DiscoverTargets(_root.FullName, ApiDirectory);

        CollectionAssert.AreEqual(new[] { FirstProto, SecondProto, "AioTieba4DotNet/Api/beta/proto files/C.proto" },
            targets.Select(target => target.ProjectRelativePath).ToArray());
        Assert.AreEqual(nested.FullName, targets[2].OutputDirectory);
        Assert.AreEqual(nested.FullName, targets[2].ProtoDirectory);
    }

    [TestMethod]
    public void TargetRejectsRootAsProtoFile()
    {
        var root = Path.GetPathRoot(_root.FullName)!;
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => new ProtoGenerationTarget("A.proto", root, ApiDirectory));
        Assert.Contains(root, error.Message);
    }

    [TestMethod]
    public void BundledToolSearchPrefersExeAndFallsBackToExtensionlessFile()
    {
        var tool = Path.Combine(_root.FullName, "protoc");
        File.WriteAllText(tool, "");
        Assert.AreEqual(tool, ProtocExecutor.FindBundledProtocPath(_root.FullName));
        File.WriteAllText(tool + ".exe", "");
        Assert.AreEqual(tool + ".exe", ProtocExecutor.FindBundledProtocPath(_root.FullName));
    }

    [TestMethod]
    public void ArgumentsPreserveWhitespace()
    {
        CreateProjectWithTargets();
        var target = ProtoGenerationPlanner.DiscoverTargets(_root.FullName, ApiDirectory)
            .Single(t => t.ProjectRelativePath == SecondProto);
        var outputDirectory = Path.Combine(ApiDirectory, "Z", "protobuf");
        var sharedDirectory = Path.Combine(ApiDirectory, "Protobuf");
        var protocPath = Path.Combine(_root.FullName, "tools", "protoc");

        var start = ProtocExecutor.CreateStartInfo(protocPath, sharedDirectory, target);

        Assert.AreEqual(protocPath, start.FileName);
        CollectionAssert.AreEqual(new[]
        {
            "--csharp_opt=serializable,internal_access",
            $"--csharp_out={outputDirectory}",
            $"--proto_path={outputDirectory}",
            $"--proto_path={sharedDirectory}",
            Path.Combine(outputDirectory, "B.proto")
        }, start.ArgumentList.ToArray());
    }

    [TestMethod]
    public async Task CancellationDuringOutputStopsBeforeGeneratingTargets()
    {
        CreateProjectWithTargets();
        var executor = new RecordingProtocExecutor();
        using var cancellation = new CancellationTokenSource();
        using var output = new PendingWriter();

        var run = ProtoGeneratorApp.RunAsync(_root.FullName, output, executor, cancellation.Token);
        Assert.IsFalse(run.IsCompleted, "The first output line should still be pending.");
        await cancellation.CancelAsync();

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.AreEqual(cancellation.Token, error.CancellationToken);
        Assert.IsTrue(run.IsCanceled);
        Assert.IsEmpty(executor.Paths);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CancellationBeforeEmptyInputOutputPreservesOriginalToken(bool synchronized)
    {
        WriteSolution();
        Directory.CreateDirectory(ApiDirectory);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        using var captured = new StringWriter();
        var output = synchronized ? TextWriter.Synchronized(captured) : captured;
        var executor = new RecordingProtocExecutor();

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ProtoGeneratorApp.RunAsync(_root.FullName, output, executor, cancellation.Token));
        Assert.AreEqual(cancellation.Token, error.CancellationToken);
        Assert.IsEmpty(captured.ToString());
        Assert.IsEmpty(executor.Paths);
    }

    [TestMethod]
    public async Task CancelsBetweenTargets()
    {
        CreateProjectWithTargets();
        using var cancellation = new CancellationTokenSource();
        var executor = new RecordingProtocExecutor(_ =>
        {
            cancellation.Cancel();
            return new ProtoExecutionResult(true, "", "", null);
        });
        Task<int> RunWithCancellationAsync() =>
            ProtoGeneratorApp.RunAsync(_root.FullName, TextWriter.Null, executor, cancellation.Token);

        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => RunWithCancellationAsync());
        Assert.AreEqual(cancellation.Token, error.CancellationToken);
        CollectionAssert.AreEqual(new[] { FirstProto }, executor.Paths);
    }

    [TestMethod]
    [DataRow(false, false, 1, "无法找到项目根目录")]
    [DataRow(true, false, 1, "找不到 API 目录")]
    [DataRow(true, true, 0, "未找到任何 .proto")]
    public async Task ReportsMissingOrEmptyInputs(bool hasSolution, bool hasApi, int expectedExitCode, string message)
    {
        if (hasSolution) WriteSolution();
        if (hasApi) Directory.CreateDirectory(ApiDirectory);
        var executor = new RecordingProtocExecutor();
        using var output = new StringWriter();

        var exitCode = await ProtoGeneratorApp.RunAsync(_root.FullName, output, executor);

        Assert.AreEqual(expectedExitCode, exitCode);
        Assert.Contains(message, output.ToString());
        Assert.IsEmpty(executor.Paths);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SelectsBundledProtocOrPath(bool hasBundledTool)
    {
        CreateProjectWithTargets();
        var bundledPath = Path.Combine(_root.FullName, OperatingSystem.IsWindows() ? "protoc.exe" : "protoc");
        if (hasBundledTool) File.WriteAllText(bundledPath, "");
        var executor = new RecordingProtocExecutor();

        var exitCode = await ProtoGeneratorApp.RunAsync(_root.FullName, TextWriter.Null, executor);

        Assert.AreEqual(0, exitCode);
        var expectedTool = hasBundledTool ? bundledPath : "protoc";
        CollectionAssert.AreEqual(new[] { expectedTool, expectedTool }, executor.ProtocPaths);
    }

    private sealed class PendingWriter : StringWriter
    {
        public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
            => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private void WriteSolution() => File.WriteAllText(Path.Combine(_root.FullName, "AioTieba4DotNet.sln"), "");

    private void CreateProjectWithTargets()
    {
        WriteSolution();
        foreach (var relativePath in new[] { SecondProto, FirstProto })
        {
            var path = Path.Combine(_root.FullName, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "syntax = \"proto3\";");
        }
    }
}
