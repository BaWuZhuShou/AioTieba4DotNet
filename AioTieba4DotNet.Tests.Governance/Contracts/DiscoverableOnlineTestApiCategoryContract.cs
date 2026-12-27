#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using AioTieba4DotNet.Tests.Platform.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[ExcludeFromCodeCoverage]
public static class DiscoverableOnlineTestApiCategoryContract
{
    public static readonly DiscoverableOnlineTestApiCategoryUsage[] DiscoverableTests = LoadDiscoverableTests();

    public static readonly string[] DiscoverableFirstClassApiCategories = BuildDiscoverableFirstClassApiCategories();

    public static DiscoverableOnlineTestApiCategoryUsage[] GetTestsForCategory(string category)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(category);

        return
        [
            .. DiscoverableTests.Where(test => test.Categories.Contains(category, StringComparer.Ordinal))
        ];
    }

    private static DiscoverableOnlineTestApiCategoryUsage[] LoadDiscoverableTests()
    {
        var discoverableTests = new List<DiscoverableOnlineTestApiCategoryUsage>();

        foreach (var projectName in OnlineTestProjectTopology.ScenarioProjectNames)
        {
            var assembly = ScenarioAssembly.Load(projectName, OnlineTestProjectTopology.Configuration);
            foreach (var testClass in TestClasses(assembly))
            {
                var classCategories = GetTestCategories(testClass.GetCustomAttributes(inherit: false));
                foreach (var testMethod in testClass.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                             .Where(IsDiscoverableTestMethod))
                {
                    var categories = ToDistinctArray(
                        classCategories.Concat(GetTestCategories(testMethod.GetCustomAttributes(inherit: false))));

                    discoverableTests.Add(new DiscoverableOnlineTestApiCategoryUsage(
                        projectName,
                        testClass,
                        testMethod,
                        categories));
                }
            }
        }

        return [.. discoverableTests];
    }

    private static string[] BuildDiscoverableFirstClassApiCategories()
    {
        return ToDistinctArray(DiscoverableTests.SelectMany(static test => test.Categories)
            .Where(OnlineTestApiCategories.IsWellFormedFirstClassCategory));
    }

    private static Type[] GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var loaderMessages = exception.LoaderExceptions
                .Where(static loaderException => loaderException is not null)
                .Select(static loaderException => loaderException!.Message)
                .ToArray();
            throw new InvalidOperationException(
                $"Failed to inspect discoverable test types in '{assembly.Location}'. Loader exceptions: {string.Join(" | ", loaderMessages)}",
                exception);
        }
    }

    internal static IEnumerable<Type> TestClasses(Assembly assembly) =>
        GetLoadableTypes(assembly).Where(IsDiscoverableTestClass);

    private static bool IsDiscoverableTestClass(Type type)
    {
        return type is { IsClass: true, IsVisible: true, IsAbstract: false }
               && type.GetCustomAttributes(inherit: false).Any(static attribute => attribute is TestClassAttribute);
    }

    private static bool IsDiscoverableTestMethod(MethodInfo method)
    {
        return method is { IsPublic: true, IsStatic: false }
               && method.GetCustomAttributes(inherit: false).Any(static attribute => attribute is TestMethodAttribute);
    }

    private static string[] GetTestCategories(IEnumerable<object> attributes)
    {
        return ToDistinctArray(
            attributes
                .OfType<TestCategoryAttribute>()
                .SelectMany(static attribute => attribute.TestCategories)
                .Where(static category => !string.IsNullOrWhiteSpace(category)));
    }

    private static string[] ToDistinctArray(IEnumerable<string> values)
    {
        var result = new List<string>();
        HashSet<string> seen = [with(StringComparer.Ordinal)];

        foreach (var value in values)
        {
            if (seen.Add(value))
                result.Add(value);
        }

        return [.. result];
    }
}

[ExcludeFromCodeCoverage]
public readonly record struct DiscoverableOnlineTestApiCategoryUsage(
    string ProjectName,
    Type TestClass,
    MethodInfo TestMethod,
    string[] Categories)
{
    public string DisplayName => $"{ProjectName}:{TestClass.FullName}.{TestMethod.Name}";
}
