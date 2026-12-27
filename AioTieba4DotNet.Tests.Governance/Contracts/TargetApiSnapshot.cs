#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Runtime.Versioning;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

internal static class TargetApiSnapshot
{
    private const string Product = "AioTieba4DotNet";

    internal static string Read(string assemblyPath, string expectedFramework)
    {
        var framework = expectedFramework switch
        {
            "net10.0" => ".NETCoreApp,Version=v10.0",
            "net11.0" => ".NETCoreApp,Version=v11.0",
            _ => throw new InvalidDataException($"未知目标框架 {expectedFramework}，程序集路径为 {assemblyPath}。")
        };
        var configuration = typeof(TargetApiSnapshot).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration
            ?? throw new InvalidDataException("Governance 缺少构建配置标识。");
        var expected = $"预期 {Product} ({configuration}, {framework})，路径为 {assemblyPath}。";
        if (!Path.IsPathFullyQualified(assemblyPath))
            throw new InvalidDataException($"{expected} 需要绝对路径。");
        if (!File.Exists(assemblyPath))
            throw new FileNotFoundException($"{expected} 请重新构建 Governance。", assemblyPath);
        if (Path.GetFileName(assemblyPath) != Product + ".dll")
            throw new InvalidDataException($"{expected} 文件名应为 {Product}.dll。");

        var manifest = Path.Combine(AppContext.BaseDirectory, $"library-dependencies-{expectedFramework}.txt");
        var dependencies = File.ReadAllLines(manifest)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase);
        foreach (var path in dependencies.Values)
        {
            if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
                throw new InvalidDataException($"依赖清单 {manifest} 中的路径无效或文件缺失：{path}。");
        }

        var context = new SnapshotContext(dependencies, manifest);
        try
        {
            var assembly = context.LoadFromAssemblyPath(assemblyPath);
            var name = assembly.GetName().Name;
            var actualConfiguration = assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration;
            var actualFramework = assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
            if (assembly.Location != Path.GetFullPath(assemblyPath) || name != Product ||
                actualConfiguration != configuration || actualFramework != framework)
                throw new InvalidDataException(
                    $"{expected} 实际加载 {name} ({actualConfiguration}, {actualFramework})，路径为 {assembly.Location}。");

            return PublicApiSnapshot.Create(assembly);
        }
        catch (ReflectionTypeLoadException exception)
        {
            // 同一缺失依赖可能影响数百个生成类型，只报告首个加载错误。
            var cause = exception.LoaderExceptions.FirstOrDefault(error => error is not null)?.GetBaseException();
            throw new InvalidDataException($"{expected} 请检查依赖清单 {manifest}。{cause?.Message}", cause);
        }
        catch (Exception exception) when (exception is BadImageFormatException or FileLoadException)
        {
            throw new InvalidDataException($"{expected} {exception.Message}", exception);
        }
        finally
        {
            context.Unload();
        }
    }

    private sealed class SnapshotContext(Dictionary<string, string> dependencies, string manifest)
        : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, Product, StringComparison.OrdinalIgnoreCase))
                throw new FileLoadException($"不能从默认上下文解析 {assemblyName}。");

            if (dependencies.TryGetValue(assemblyName.Name!, out var path))
                return LoadFromAssemblyPath(path);

            // 仅允许共享运行时程序集，缺失包不能回退到测试宿主加载的另一目标版本。
            if (File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), assemblyName.Name + ".dll")))
                return null;

            throw new FileLoadException($"依赖清单 {manifest} 缺少 {assemblyName}。");
        }
    }
}
