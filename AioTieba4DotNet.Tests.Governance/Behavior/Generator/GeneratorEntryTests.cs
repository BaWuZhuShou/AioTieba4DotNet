#nullable enable
using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ProtoGenerator;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Generator;

[TestClass]
public sealed class GeneratorEntryTests
{
    [TestMethod]
    [DoNotParallelize]
    [DataRow(true, 0, "未找到任何 .proto")]
    [DataRow(false, 1, "找不到 API 目录")]
    public void EntryPointReturnsResultFromTemporaryProject(bool createApi, int expectedExitCode, string message)
    {
        const string baseKey = "APP_CONTEXT_BASE_DIRECTORY";
        var previousBase = AppContext.GetData(baseKey);
        var previousOutput = Console.Out;
        var previousDirectory = Environment.CurrentDirectory;
        var root = Directory.CreateTempSubdirectory("generator entry ");
        using var output = new StringWriter();
        try
        {
            File.WriteAllText(Path.Join(root.FullName, "AioTieba4DotNet.sln"), "");
            var api = Path.Join(root.FullName, "AioTieba4DotNet", "Api");
            if (createApi) Directory.CreateDirectory(api);
            var tools = root.CreateSubdirectory("tools").FullName;
            var bundledPath = Path.Join(tools, "protoc");
            File.WriteAllText(bundledPath, "");
            Environment.CurrentDirectory = root.FullName;
            AppContext.SetData(baseKey, tools);
            Console.SetOut(output);

            // 入口会向上找解决方案。先确认它只能发现临时项目，且没有待生成的协议。
            Assert.AreEqual(tools, AppContext.BaseDirectory);
            Assert.AreEqual(root.FullName, ProtoGenerationPlanner.FindProjectRoot(AppContext.BaseDirectory));
            if (createApi) Assert.IsEmpty(ProtoGenerationPlanner.DiscoverTargets(root.FullName, api));

            var entry = typeof(ProtoGeneratorApp).Assembly.EntryPoint!;
            var exitCode = (int)entry.Invoke(null, [Array.Empty<string>()])!;

            Assert.AreEqual(expectedExitCode, exitCode);
            Assert.Contains(bundledPath, output.ToString());
            Assert.Contains(message, output.ToString());
            Assert.IsEmpty(root.GetFiles("*.cs", SearchOption.AllDirectories));
        }
        finally
        {
            Console.SetOut(previousOutput);
            AppContext.SetData(baseKey, previousBase);
            Environment.CurrentDirectory = previousDirectory;
            root.Delete(recursive: true);
        }
    }
}
