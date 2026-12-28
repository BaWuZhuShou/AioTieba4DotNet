#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using AioTieba4DotNet.Tests.Platform.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class PublicApiBaselineContractTests
{
    [TestMethod]
    public void BothLibraryTargetsMatchApprovedApi()
    {
        using var stream = typeof(PublicApiBaselineContractTests).Assembly.GetManifestResourceStream(
            "AioTieba4DotNet.Tests.Governance.Contracts.Baselines.public-api.txt");
        Assert.IsNotNull(stream, "必须嵌入已经评审的公开 API 基线；测试不会生成或接受基线。");
        using var reader = new StreamReader(stream);
        var expected = reader.ReadToEnd();
        var (path10, path11) = LibraryTargets();

        Assert.IsTrue(expected.Length > 0, "公开 API 基线不能为空。");
        Assert.IsNull(PublicApiSnapshot.Difference(expected, TargetApiSnapshot.Read(path10, "net10.0")), path10);
        Assert.IsNull(PublicApiSnapshot.Difference(expected, TargetApiSnapshot.Read(path11, "net11.0")), path11);
    }

    [TestMethod]
    public void ReusingNet11AsNet10IsRejected()
    {
        var (_, path11) = LibraryTargets();
        var mismatch = Assert.ThrowsExactly<InvalidDataException>(() => TargetApiSnapshot.Read(path11, "net10.0"));
        Assert.Contains(path11, mismatch.Message);
        Assert.Contains(".NETCoreApp,Version=v10.0", mismatch.Message);
        Assert.Contains(".NETCoreApp,Version=v11.0", mismatch.Message);

        var wrong = typeof(PublicApiBaselineContractTests).Assembly.Location;
        var invalid = Assert.ThrowsExactly<InvalidDataException>(() => TargetApiSnapshot.Read(wrong, "net11.0"));
        Assert.Contains(wrong, invalid.Message);

        var missing = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "AioTieba4DotNet.dll");
        var absent = Assert.ThrowsExactly<FileNotFoundException>(() => TargetApiSnapshot.Read(missing, "net10.0"));
        Assert.AreEqual(missing, absent.FileName);
    }

    [TestMethod]
    public void MissingNet10PackageCannotFallBackToSharedRuntime()
    {
        AssertInvalidNet10Dependency(typeof(Microsoft.Extensions.Logging.ILogger), null);
    }

    [TestMethod]
    public void SameNamedNet11PackageCannotReplaceNet10Asset()
    {
        var logger = typeof(Microsoft.Extensions.Logging.LoggerFactory);
        var package = Path.GetFileName(logger.Assembly.Location);
        var replacement = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "library-dependencies-net11.0.txt"))
            .Single(path => Path.GetFileName(path) == package);
        AssertInvalidNet10Dependency(logger, replacement);
    }

    private static void AssertInvalidNet10Dependency(Type packageType, string? replacement)
    {
        var (path10, _) = LibraryTargets();
        var package = Path.GetFileName(packageType.Assembly.Location);
        var dependencies = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "library-dependencies-net10.0.txt"));
        var omitted = dependencies.Single(path => Path.GetFileName(path) == package);
        var directory = Directory.CreateTempSubdirectory();
        var manifest = Path.Combine(directory.FullName, "dependencies.txt");
        try
        {
            var remaining = dependencies.Except([omitted]);
            File.WriteAllLines(manifest, replacement is null ? remaining : remaining.Append(replacement));
            var error = Assert.ThrowsExactly<InvalidDataException>(() => TargetApiSnapshot.Read(path10, "net10.0", manifest));
            Assert.Contains(package, error.Message);
            Assert.Contains(Path.ChangeExtension(path10, ".deps.json"), error.Message);
            Assert.Contains(manifest, error.Message);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static (string Path10, string Path11) LibraryTargets()
    {
        var manifest = Path.Combine(AppContext.BaseDirectory, "library-targets.txt");
        var lines = File.ReadAllLines(manifest);
        Assert.HasCount(2, lines, manifest);
        Assert.StartsWith("net10.0=", lines[0], manifest);
        Assert.StartsWith("net11.0=", lines[1], manifest);
        var path10 = lines[0]["net10.0=".Length..];
        var path11 = lines[1]["net11.0=".Length..];
        Assert.AreNotEqual(Path.GetFullPath(path10), Path.GetFullPath(path11), manifest);
        return (path10, path11);
    }

    [TestMethod]
    public void SnapshotDistinguishesDefaultsNullabilityAccessorsAndParameterModifiers()
    {
        var snapshot = PublicApiSnapshot.Create([typeof(SignatureFixture)]);
        var method = Line(snapshot, "method ", " Parameters ");
        Assert.Contains("value:System.Int32& in=False out=False optional=False", method);
        Assert.Contains("input:System.Int32& in=True out=False", method);
        Assert.Contains("output:System.Int32& in=False out=True", method);
        Assert.Contains("count:System.Int32 in=False out=False optional=True default=7", method);
        Assert.Contains("text:System.String in=False out=False optional=True default=\"a\\nb\"", method);
        Assert.Contains("cancellationToken:System.Threading.CancellationToken in=False out=False optional=True default=null", method);
        Assert.Contains("System.ParamArrayAttribute", Line(snapshot, "method ", " Many "));
        Assert.Contains("default=1.25", Line(snapshot, "method ", " Price "));
        Assert.Contains("returns=<return>:System.String", Line(snapshot, "method ", " Returns "));
        Assert.Contains("nullability=NotNull/NotNull<Nullable/Nullable>", Line(snapshot, "property ", ".NullableItems "));
        Assert.Contains("nullability=NotNull/NotNull<NotNull/NotNull>", Line(snapshot, "property ", ".NonNullableItems "));
        Assert.Contains("| set=private", Line(snapshot, "property ", ".Restricted "));
        Assert.Contains("System.Runtime.CompilerServices.IsExternalInit", Line(snapshot, "property ", ".Initial "));
        Assert.Contains("index=(index:System.Int32", Line(snapshot, "property ", ".Item "));
        Assert.Contains("System.Text.Json.Serialization.JsonPropertyNameAttribute(System.String:\"wire_name\")", Line(snapshot, "property ", ".Serialized "));
        Assert.Contains("System.Text.Json.Serialization.JsonIgnoreAttribute(){property:Condition=System.Text.Json.Serialization.JsonIgnoreCondition:3}", Line(snapshot, "property ", ".Serialized "));
    }

    [TestMethod]
    public void SnapshotIncludesGenericConstraintsInheritanceVisibilityEventsAndConstants()
    {
        var snapshot = PublicApiSnapshot.Create([
            typeof(GenericFixture<>), typeof(GenericFixture<>.Nested<>), typeof(FixtureEnum), typeof(SignatureFixture),
            typeof(SignatureFixture).GetNestedType("ProtectedNested", BindingFlags.NonPublic)!, typeof(IProducer<>)
        ]);
        Assert.Contains("!T:ReferenceTypeConstraint, DefaultConstructorConstraint constraints=[System.IDisposable]", Line(snapshot, "type ", "+GenericFixture`1<"));
        Assert.Contains("declaring=AioTieba4DotNet.Tests.Governance.Contracts.PublicApiBaselineContractTests+GenericFixture`1<!T>", Line(snapshot, "type ", "+Nested`1<"));
        Assert.Contains("!T:Covariant", Line(snapshot, "type ", "+IProducer`1<"));
        Assert.Contains("underlying=System.UInt64", Line(snapshot, "type ", "+FixtureEnum "));
        Assert.Contains("value=18446744073709551615", Line(snapshot, "field ", ".Maximum "));
        Assert.Contains("literal=True", Line(snapshot, "field ", ".Answer "));
        Assert.Contains("value=42", Line(snapshot, "field ", ".Answer "));
        Assert.Contains("protected internal", Line(snapshot, "field ", ".State "));
        Assert.Contains("protected .ctor", Line(snapshot, "ctor ", "+SignatureFixture "));
        Assert.Contains("add={public add_Changed", Line(snapshot, "event ", ".Changed "));
        Assert.Contains("static=True", Line(snapshot, "method ", " op_Addition "));
        Assert.Contains("!!TResult:NotNullableValueTypeConstraint, DefaultConstructorConstraint", Line(snapshot, "method ", " Convert "));
        Assert.Contains("values:System.String[,]", Line(snapshot, "method ", " Convert "));
        Assert.Contains("virtual=True", Line(snapshot, "method ", " Returns "));
        Assert.Contains("nested protected", Line(snapshot, "type ", "+ProtectedNested "));
        Assert.IsFalse(snapshot.Contains("Hidden", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SnapshotIsCultureAndInputOrderIndependentAndReportsMetadataDifferences()
    {
        var types = new[] { typeof(SignatureFixture), typeof(FixtureEnum) };
        var originalCulture = CultureInfo.CurrentCulture;
        string expected;
        string actual;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            expected = PublicApiSnapshot.Create(types);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            actual = PublicApiSnapshot.Create(types.Reverse());
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        Assert.IsNull(PublicApiSnapshot.Difference(expected, actual));
        Assert.IsNull(PublicApiSnapshot.Difference(expected.Replace("\n", "\r\n", StringComparison.Ordinal), actual));
        foreach (var (before, after) in new[]
                 {
                     ("default=7", "default=8"), ("value=42", "value=43"),
                     ("NotNull/NotNull<Nullable/Nullable>", "NotNull/NotNull<NotNull/NotNull>"),
                     ("| set=private", "| set=internal"), ("in=True", "in=False")
                 })
        {
            Assert.IsNotNull(PublicApiSnapshot.Difference(expected, actual.Replace(before, after, StringComparison.Ordinal)), before);
        }

        Assert.IsNotNull(PublicApiSnapshot.Difference(expected, actual + "new member\n"));
        Assert.IsNotNull(PublicApiSnapshot.Difference(expected, ""));
    }

    [TestMethod]
    public void SnapshotDistinguishesNullabilityInBaseInterfacesAndGenericConstraints()
    {
        foreach (var (nullable, required) in new[]
                 {
                     (typeof(NullableBase), typeof(RequiredBase)),
                     (typeof(INullableBase), typeof(IRequiredBase)),
                     (typeof(NullableConstraint<>), typeof(RequiredConstraint<>)),
                     (typeof(NullableMethodConstraint), typeof(RequiredMethodConstraint))
                 })
        {
            // 仅统一夹具名称；两个真实 C# 声明的唯一签名差别是 string? / string。
            var nullableSnapshot = PublicApiSnapshot.Create([nullable]).Replace(nullable.Name, "Shape", StringComparison.Ordinal);
            var requiredSnapshot = PublicApiSnapshot.Create([required]).Replace(required.Name, "Shape", StringComparison.Ordinal);
            Assert.IsNotNull(PublicApiSnapshot.Difference(nullableSnapshot, requiredSnapshot), nullable.Name);
        }

        Assert.Contains(
            "System.Runtime.CompilerServices.NullableAttribute(System.Byte[]:[System.Byte:0,System.Byte:2])",
            PublicApiSnapshot.Create([typeof(NullableBase)]));
        Assert.Contains(
            "interface-nullability=[AioTieba4DotNet.Tests.Governance.Contracts.PublicApiBaselineContractTests+IProducer`1<System.String>:0100",
            PublicApiSnapshot.Create([typeof(INullableBase)]));
        Assert.Contains(
            "constraint-nullability=[System.Collections.Generic.IEnumerable`1<System.String>:0100",
            PublicApiSnapshot.Create([typeof(NullableConstraint<>)]));
        Assert.Contains(
            "System.Runtime.CompilerServices.NullableAttribute",
            PublicApiSnapshot.Create([typeof(AioTieba4DotNet.Models.Forums.RoomList)]));
    }

    private static string Line(string snapshot, string prefix, string fragment) => snapshot.Split('\n')
        .Single(line => line.StartsWith(prefix, StringComparison.Ordinal) &&
                        (prefix == "type " ? line.Split('|')[0] : line).Contains(fragment, StringComparison.Ordinal));

    public class SignatureFixture
    {
        protected SignatureFixture() { }
        public const int Answer = 42;
        protected internal readonly int State;
        private protected int HiddenField;
        protected class ProtectedNested { }
        private class HiddenNested { }
        public List<string?> NullableItems { get; } = [];
        public List<string> NonNullableItems { get; } = [];
        public string Restricted { get; private set; } = "";
        public string Initial { get; init; } = "";
        public string this[int index] => index.ToString(CultureInfo.InvariantCulture);
        [JsonPropertyName("wire_name")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Serialized { get; set; }
        public event EventHandler? Changed { add { } remove { } }
        public static SignatureFixture operator +(SignatureFixture left, SignatureFixture right) => left;
        public virtual string? Returns() => null;
        public static void Parameters(ref int value, in int input, out int output, int count = 7,
            string? text = "a\nb", System.Threading.CancellationToken cancellationToken = default) => output = input;
        public static void Many(params string[] values) { }
        public static decimal Price(decimal amount = 1.25m) => amount;
        public static TResult Convert<TResult>(string[,] values) where TResult : struct => default;
    }

    public class GenericFixture<T> where T : class, IDisposable, new()
    {
        public class Nested<TValue> where TValue : unmanaged { }
    }

    public interface IProducer<out T> { T Get(); }
    public enum FixtureEnum : ulong { Zero = 0, Maximum = ulong.MaxValue }
    public sealed class NullableBase : List<string?> { }
    public sealed class RequiredBase : List<string> { }
    public interface INullableBase : IProducer<string?> { }
    public interface IRequiredBase : IProducer<string> { }
    public sealed class NullableConstraint<T> where T : IEnumerable<string?> { }
    public sealed class RequiredConstraint<T> where T : IEnumerable<string> { }
    public sealed class NullableMethodConstraint
    {
        public static void Handle<T>() where T : IEnumerable<string?> { }
    }
    public sealed class RequiredMethodConstraint
    {
        public static void Handle<T>() where T : IEnumerable<string> { }
    }
}
