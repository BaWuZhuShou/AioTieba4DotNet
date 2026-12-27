#nullable enable
using System;
using System.IO;
using System.Reflection;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

internal static class ScenarioAssembly
{
    internal static Assembly Load(string projectName, string configuration)
    {
        var manifest = Path.Combine(AppContext.BaseDirectory, "online-target.txt");
        if (!File.Exists(manifest))
            throw new FileNotFoundException(
                $"Missing '{manifest}' for {projectName} ({configuration}). Rebuild Governance.", manifest);

        var targets = File.ReadAllLines(manifest);
        if (targets.Length != 1 || !Path.IsPathFullyQualified(targets[0]))
            throw new InvalidDataException(
                $"Expected one absolute path in '{manifest}' for {projectName} ({configuration}).");

        return LoadVerified(targets[0], projectName, configuration);
    }

    internal static string Resolve(string targetPath, string projectName, string configuration) =>
        LoadVerified(targetPath, projectName, configuration).Location;

    private static Assembly LoadVerified(string targetPath, string projectName, string configuration)
    {
        var expected = $"Expected {projectName} ({configuration}) at '{targetPath}'.";
        if (!File.Exists(targetPath))
            throw new FileNotFoundException($"{expected} Rebuild Governance.", targetPath);

        Assembly assembly;
        try
        {
            // 按文件隔离加载，避免默认上下文把另一目录的同名程序集当成本次产物。
            assembly = Assembly.LoadFile(targetPath);
        }
        catch (Exception exception) when (exception is BadImageFormatException or FileLoadException)
        {
            throw new InvalidDataException($"{expected} {exception.Message}", exception);
        }

        var name = assembly.GetName().Name;
        var actualConfiguration = assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration;
        if (assembly.Location != Path.GetFullPath(targetPath) || name != projectName || actualConfiguration != configuration)
            throw new InvalidDataException(
                $"{expected} Loaded {name} ({actualConfiguration}) at '{assembly.Location}'.");

        return assembly;
    }
}
