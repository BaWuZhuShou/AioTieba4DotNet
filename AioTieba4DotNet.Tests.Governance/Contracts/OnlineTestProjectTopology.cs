using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using AioTieba4DotNet.Tests.Platform.Support;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[ExcludeFromCodeCoverage]
public static class OnlineTestProjectTopology
{
    internal static readonly string Configuration = typeof(OnlineTestProjectTopology).Assembly
        .GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;

    public const string Platform = "AioTieba4DotNet.Tests.Platform";
    public const string Online = "AioTieba4DotNet.Tests.Online";
    public const string Governance = "AioTieba4DotNet.Tests.Governance";

    public static readonly string[] ProjectNames =
    [
        Platform,
        Online,
        Governance
    ];

    public static readonly string[] TestProjectNames =
    [
        Online,
        Governance
    ];

    public static readonly string[] ContractProjectNames =
    [
        Governance
    ];

    public static readonly string[] ScenarioProjectNames =
    [
        Online
    ];

    internal static string[] GetSourceFiles(string projectName)
    {
        var directory = RepositoryPaths.GetProjectDirectory(projectName);
        return Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !RepositoryPaths.IsBuildArtifact(Path.GetRelativePath(directory, path)))
            .ToArray();
    }
}
