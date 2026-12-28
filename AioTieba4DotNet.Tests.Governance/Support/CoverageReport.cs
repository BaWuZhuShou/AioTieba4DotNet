#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AioTieba4DotNet.Tests.Governance.Support;

internal static class CoverageReport
{
    private readonly record struct Line(long Hits, long Branches, long HitBranches);

    internal static (long Lines, long HitLines, long Branches, long HitBranches) Read(Stream cobertura) =>
        ReadReport(XDocument.Load(cobertura).Root!, null);

    internal static (long Lines, long HitLines, long Branches, long HitBranches) Read(Stream cobertura, Stream json)
    {
        var root = XDocument.Load(cobertura).Root!;
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var source = root.Element("sources")?.Elements("source").SingleOrDefault()?.Value;
        if (string.IsNullOrWhiteSpace(source))
            throw new InvalidDataException("Missing Cobertura source root.");

        var classes = new Dictionary<(string File, string Type), JsonElement>();
        foreach (var module in document.RootElement.EnumerateObject())
        {
            if (module.Name is not ("AioTieba4DotNet.dll" or "ProtoGenerator.dll"))
                throw new InvalidDataException($"Unexpected JSON module {module.Name}.");
            foreach (var file in module.Value.EnumerateObject())
            {
                var relative = Path.GetRelativePath(source.Replace('\\', '/'), file.Name.Replace('\\', '/'));
                var path = SourceFile(relative, Path.GetFileNameWithoutExtension(module.Name));
                foreach (var type in file.Value.EnumerateObject())
                    if (!classes.TryAdd((path, type.Name), type.Value))
                        throw new InvalidDataException($"Duplicate JSON class {type.Name} in {path}.");
            }
        }
        return ReadReport(root, classes);
    }

    private static (long Lines, long HitLines, long Branches, long HitBranches) ReadReport(
        XElement root, Dictionary<(string File, string Type), JsonElement>? classes)
    {
        var packages = root.Elements("packages").Elements("package").ToArray();
        if (root.Name != "coverage" || packages.Length != 2 ||
            !packages.Select(p => (string?)p.Attribute("name")).Order(StringComparer.Ordinal)
                .SequenceEqual(["AioTieba4DotNet", "ProtoGenerator"]))
            throw new InvalidDataException("Expected exactly one AioTieba4DotNet and one ProtoGenerator package.");

        long lines = 0, hitLines = 0, branches = 0, hitBranches = 0;
        foreach (var package in packages)
        {
            var module = package.Attribute("name")!.Value;
            var locations = new Dictionary<(string File, long Number), Line>();
            foreach (var type in package.Elements("classes").Elements("class"))
            {
                var file = SourceFile((string?)type.Attribute("filename"), module);
                var entries = ReadLines(type);
                if (classes is not null)
                {
                    var name = (string?)type.Attribute("name") ?? "";
                    if (!classes.Remove((file, name), out var methods))
                        throw new InvalidDataException($"Missing or duplicate class {name} in {file}.");
                    VerifyMethods(type, name, entries, methods);
                }
                foreach (var (number, entry) in entries)
                    if (!locations.TryAdd((file, number), entry) && locations[(file, number)] != entry)
                        throw new InvalidDataException($"Conflicting coverage for {file}:{number}.");
            }

            var covered = locations.Values.LongCount(l => l.Hits > 0);
            var totalBranches = locations.Values.Sum(l => l.Branches);
            var coveredBranches = locations.Values.Sum(l => l.HitBranches);
            if (locations.Count == 0 || totalBranches == 0 || covered == 0)
                throw new InvalidDataException($"{module} must have executable lines, hits and branches.");
            Console.WriteLine($"{module} lines {covered}/{locations.Count}, branches {coveredBranches}/{totalBranches}");
            lines += locations.Count;
            hitLines += covered;
            branches += totalBranches;
            hitBranches += coveredBranches;
        }

        if (classes is { Count: > 0 })
            throw new InvalidDataException($"Unexpected JSON class {classes.Keys.First()}.");
        var reported = (Count(root, "lines-valid"), Count(root, "lines-covered"),
            Count(root, "branches-valid"), Count(root, "branches-covered"));
        var actual = (lines, hitLines, branches, hitBranches);
        if (reported != actual)
            throw new InvalidDataException($"Cobertura totals {reported} differ from source counts {actual}.");
        return actual;
    }

    private static void VerifyMethods(XElement type, string name, Dictionary<long, Line> entries, JsonElement methods)
    {
        var remaining = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var method in methods.EnumerateObject())
        {
            var key = method.Name.Split(" " + name + "::", StringSplitOptions.None);
            if (key.Length != 2 || !remaining.TryAdd(key[1], method.Value))
                throw new InvalidDataException($"Invalid method identity {method.Name}.");
        }

        var displays = type.Elements("lines").Concat(type.Elements("methods").Elements("method").Elements("lines"))
            .Elements("line").ToLookup(line => Count(line, "number"));
        var seen = new HashSet<long>();
        var omitted = new List<(long Number, bool Hit)>();
        foreach (var method in type.Elements("methods").Elements("method"))
        {
            var signature = (string?)method.Attribute("name") + (string?)method.Attribute("signature");
            if (!remaining.Remove(signature, out var data))
                throw new InvalidDataException($"Missing or duplicate method {name}::{signature}.");

            var lines = ReadLines(method);
            var jsonLines = data.GetProperty("Lines");
            var branches = ReadBranches(data, signature);
            foreach (var (number, line) in lines)
            {
                if (!seen.Add(number) || !entries.TryGetValue(number, out var entry) || entry != line ||
                    !jsonLines.TryGetProperty(number.ToString(CultureInfo.InvariantCulture), out var hits) ||
                    hits.GetInt64() != line.Hits || branches[number].LongCount() != line.Branches ||
                    branches[number].LongCount(branch => branch.Hit) != line.HitBranches)
                    throw new InvalidDataException($"Inconsistent coverage for {name}::{signature} at line {number}.");
                VerifyConditions(displays[number], branches[number], name, signature, number);
            }
            if (jsonLines.EnumerateObject().Count() != lines.Count)
                throw new InvalidDataException($"Unexpected JSON lines for {name}::{signature}.");

            foreach (var group in branches.Where(group => !lines.ContainsKey(group.Key)))
                omitted.AddRange(group.Select(branch => (group.Key, branch.Hit)));
        }
        if (remaining.Count != 0 || seen.Count != entries.Count)
            throw new InvalidDataException($"Mismatched methods or class lines for {name}.");

        // Coverlet 10.1.1 omits initializer branches when another method (e.g. a getter)
        // owns the line. Require that method's line in both reports before counting them.
        foreach (var (number, hit) in omitted)
        {
            if (!entries.TryGetValue(number, out var line))
                throw new InvalidDataException($"Unmapped JSON branch for {name} at line {number}.");
            entries[number] = new Line(line.Hits, line.Branches + 1, line.HitBranches + (hit ? 1 : 0));
        }
    }

    private static void VerifyConditions(IEnumerable<XElement> displays, IEnumerable<(int Offset, bool Hit)> branches,
        string name, string signature, long number)
    {
        // Coverlet truncates condition percentages to hundredths, e.g. 14/22 is 63.63%.
        var expected = branches.GroupBy(branch => branch.Offset).ToDictionary(group => (long)group.Key,
            group => decimal.Truncate(10000m * group.Count(branch => branch.Hit) / group.Count()) / 100m);
        foreach (var display in displays)
        {
            var seen = new HashSet<long>();
            foreach (var condition in display.Elements("conditions").Elements("condition"))
            {
                var offset = Count(condition, "number");
                var coverage = (string?)condition.Attribute("coverage") ?? "";
                if (!seen.Add(offset) || !expected.TryGetValue(offset, out var percentage) || !coverage.EndsWith('%') ||
                    !decimal.TryParse(coverage.AsSpan(0, coverage.Length - 1), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var actual) || percentage != actual)
                    throw new InvalidDataException($"Invalid condition for {name}::{signature} at line {number}, offset {offset}.");
            }
            if (seen.Count != expected.Count)
                throw new InvalidDataException($"Missing conditions for {name}::{signature} at line {number}.");
        }
    }

    private static ILookup<long, (int Offset, bool Hit)> ReadBranches(JsonElement method, string signature)
    {
        var paths = new HashSet<(long Number, int Offset, int Path)>();
        var result = new List<(long Number, int Offset, bool Hit)>();
        foreach (var branch in method.GetProperty("Branches").EnumerateArray())
        {
            var number = branch.GetProperty("Line").GetInt64();
            var offset = branch.GetProperty("Offset").GetInt32();
            var path = branch.GetProperty("Path").GetInt32();
            var hits = branch.GetProperty("Hits").GetInt64();
            if (offset < 0 || path < 0 || hits < 0 || !paths.Add((number, offset, path)))
                throw new InvalidDataException($"Invalid or duplicate branch for {signature} at line {number}.");
            result.Add((number, offset, hits > 0));
        }
        return result.ToLookup(b => b.Number, b => (b.Offset, b.Hit));
    }

    private static string SourceFile(string? file, string module)
    {
        if (string.IsNullOrWhiteSpace(file))
            throw new InvalidDataException("Missing source filename.");

        var path = Path.GetRelativePath(".", Path.GetFullPath(file.Replace('\\', '/'))).Replace('\\', '/');
        var parts = path.Split('/');
        if (parts[0] != module || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || parts.Contains("protobuf", StringComparer.OrdinalIgnoreCase) || parts.Contains("obj", StringComparer.OrdinalIgnoreCase)
            || path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Unexpected source for {module}: {file}.");
        return path;
    }

    private static Dictionary<long, Line> ReadLines(XElement parent)
    {
        var lines = new Dictionary<long, Line>();
        foreach (var line in parent.Elements("lines").Elements("line"))
        {
            var number = Count(line, "number");
            var stats = ReadLine(line);
            if (number == 0 || (!lines.TryAdd(number, stats) && lines[number] != stats))
                throw new InvalidDataException($"Invalid or conflicting coverage for line {number}.");
        }
        return lines;
    }

    private static Line ReadLine(XElement line)
    {
        var hits = Count(line, "hits");
        var coverage = (string?)line.Attribute("condition-coverage");
        if (!bool.TryParse((string?)line.Attribute("branch") ?? "false", out var branch))
            throw new InvalidDataException($"Invalid branch flag in {line}.");
        if (!branch && coverage is null)
            return new Line(hits, 0, 0);

        var match = Regex.Match(
            coverage ?? "",
            @"^([0-9]+(?:\.[0-9]+)?)% \(([0-9]+)/([0-9]+)\)$",
            RegexOptions.None,
            TimeSpan.FromSeconds(1));
        if (!branch || !match.Success ||
            !decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percentage) ||
            !long.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var covered) ||
            !long.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var total) ||
            total == 0 || covered > total || percentage > 100 || Math.Abs(percentage - 100m * covered / total) >= 0.01m)
            throw new InvalidDataException($"Invalid branch counts in {line}.");
        return new Line(hits, total, covered);
    }

    private static long Count(XElement element, string name) =>
        long.TryParse((string?)element.Attribute(name), NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : throw new InvalidDataException($"Invalid {name} on {element.Name}.");
}
