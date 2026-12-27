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
