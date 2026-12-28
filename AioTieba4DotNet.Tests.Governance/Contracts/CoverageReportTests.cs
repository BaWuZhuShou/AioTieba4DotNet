#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AioTieba4DotNet.Tests.Governance.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AioTieba4DotNet.Tests.Governance.Contracts;

[TestClass]
public sealed class CoverageReportTests
{
    private const string Report = """
        <coverage lines-valid="4" lines-covered="3" branches-valid="4" branches-covered="1">
          <packages>
            <package name="AioTieba4DotNet">
              <classes>
                <class filename="AioTieba4DotNet/Client.cs">
                  <methods><method><lines><line number="1" hits="1" /></lines></method></methods>
                  <lines>
                    <line number="1" hits="2" branch="true" condition-coverage="50% (1/2)" />
                    <line number="2" hits="1" />
                  </lines>
                </class>
              </classes>
            </package>
            <package name="ProtoGenerator">
              <classes>
                <class filename="ProtoGenerator/Program.cs">
                  <lines>
                    <line number="1" hits="0" branch="true" condition-coverage="0% (0/2)" />
                    <line number="2" hits="1" />
                  </lines>
                </class>
              </classes>
            </package>
          </packages>
        </coverage>
        """;

    [TestMethod]
    public void CountsOnlyBothProductModules()
    {
        using var bothModules = Open(XElement.Parse(Report));
        Assert.AreEqual((4L, 3L, 4L, 1L), CoverageReport.Read(bothModules));
    }

    [TestMethod]
    public void CountsRepeatedSourceLocationOnce()
    {
        var xml = XElement.Parse(Report);
        var first = xml.Descendants("class").First();
        var duplicate = new XElement(first);
        duplicate.SetAttributeValue("filename", @"AioTieba4DotNet\.\Client.cs");
        first.AddAfterSelf(duplicate);

        using var input = Open(xml);
        Assert.AreEqual((4L, 3L, 4L, 1L), CoverageReport.Read(input));
    }

    [TestMethod]
    public void RejectsMissingOrDuplicatePackages()
    {
        var xml = XElement.Parse(Report);
        var generator = xml.Descendants("package").Last();
        generator.AddAfterSelf(new XElement(generator));
        Reject(xml);

        xml.Descendants("package").Skip(1).Remove();
        xml.SetAttributeValue("lines-valid", 2);
        xml.SetAttributeValue("lines-covered", 2);
        xml.SetAttributeValue("branches-valid", 2);
        Reject(xml);
    }

    [TestMethod]
    public void RejectsEmptyModuleEvenWhenTotalsMatch()
    {
        var xml = XElement.Parse(Report);
        var lines = xml.Descendants("class").Last().Element("lines")!;
        lines.Elements().First().ReplaceWith(new XElement("line", new XAttribute("number", 1), new XAttribute("hits", 0)));
        xml.SetAttributeValue("branches-valid", 2);
        Reject(xml);

        lines.RemoveNodes();
        xml.SetAttributeValue("lines-valid", 2);
        xml.SetAttributeValue("lines-covered", 2);
        Reject(xml);
    }

    [TestMethod]
    [DataRow("Api/Protobuf/Response.cs")]
    [DataRow(@"Api\Profile\protobuf\Response.cs")]
    [DataRow("obj/Release/Source.cs")]
    [DataRow("Client.g.cs")]
    [DataRow("Client.g.i.cs")]
    [DataRow("Client.generated.cs")]
    [DataRow("../AioTieba4DotNet.Tests.Platform/Source.cs")]
    public void RejectsSourcesOutsideHandwrittenCode(string path)
    {
        var xml = XElement.Parse(Report);
        xml.Descendants("class").First().SetAttributeValue("filename", "AioTieba4DotNet/" + path);
        Reject(xml);
    }

    [TestMethod]
    [DataRow("ProtoGenerator", "AioTieba4DotNet.Tests.Platform")]
    [DataRow("lines-valid=\"4\"", "lines-valid=\"5\"")]
    [DataRow("lines-covered=\"3\"", "lines-covered=\"2\"")]
    [DataRow("branches-valid=\"4\"", "branches-valid=\"3\"")]
    [DataRow("branches-covered=\"1\"", "branches-covered=\"2\"")]
    [DataRow("50% (1/2)", "150% (3/2)")]
    [DataRow("50% (1/2)", "50%")]
    [DataRow("50% (1/2)", "0% (1/2)")]
    [DataRow("hits=\"2\"", "hits=\"-1\"")]
    public void RejectsUnexpectedModuleOrInconsistentCounts(string oldValue, string newValue) =>
        Reject(XElement.Parse(Report.Replace(oldValue, newValue, StringComparison.Ordinal)));

    [TestMethod]
    public void RejectsContradictoryBranchCountsForSameLine()
    {
        var xml = XElement.Parse(Report);
        var first = xml.Descendants("class").First().Element("lines")!.Elements().First();
        var duplicate = new XElement(first);
        duplicate.SetAttributeValue("condition-coverage", "100% (2/2)");
        first.AddAfterSelf(duplicate);
        Reject(xml);
    }

    private const string PairedXml = """
        <coverage lines-valid="3" lines-covered="3" branches-valid="6" branches-covered="4">
          <sources><source>/src/</source></sources>
          <packages>
            <package name="AioTieba4DotNet"><classes>
              <class name="Client" filename="AioTieba4DotNet/Client.cs">
                <methods>
                  <method name="get_Value" signature="()"><lines><line number="5" hits="4" branch="False"/></lines></method>
                  <method name=".ctor" signature="(System.String)"><lines><line number="6" hits="2"/></lines></method>
                </methods>
                <lines><line number="5" hits="4"/><line number="6" hits="2"/></lines>
              </class>
            </classes></package>
            <package name="ProtoGenerator"><classes>
              <class name="Program" filename="ProtoGenerator/Program.cs">
                <methods>
                  <method name="Run" signature="()">
                    <lines><line number="7" hits="3" branch="True" condition-coverage="75% (3/4)">
                      <conditions>
                        <condition number="58" coverage="50%"/>
                        <condition number="121" coverage="100%"/>
                      </conditions>
                    </line></lines>
                  </method>
                </methods>
                <lines><line number="7" hits="3" branch="True" condition-coverage="75% (3/4)">
                  <conditions>
                    <condition number="58" coverage="50%"/>
                    <condition number="121" coverage="100%"/>
                  </conditions>
                </line></lines>
              </class>
            </classes></package>
          </packages>
        </coverage>
        """;

    private const string PairedJson = """
        {
          "AioTieba4DotNet.dll": {"/src/AioTieba4DotNet/Client.cs": {"Client": {
            "System.String Client::get_Value()": {"Lines":{"5":4},"Branches":[]},
            "System.Void Client::.ctor(System.String)": {"Lines":{"6":2},"Branches":[
              {"Line":5,"Hits":0,"Offset":30,"Path":0},{"Line":5,"Hits":2,"Offset":30,"Path":1}
            ]}
          }}},
          "ProtoGenerator.dll": {"/src/ProtoGenerator/Program.cs": {"Program": {
            "System.Void Program::Run()": {"Lines":{"7":3},"Branches":[
              {"Line":7,"Hits":1,"Offset":58,"Path":0},{"Line":7,"Hits":0,"Offset":58,"Path":1},
              {"Line":7,"Hits":2,"Offset":121,"Path":0},{"Line":7,"Hits":3,"Offset":121,"Path":1}
            ]}
          }}}
        }
        """;

    [TestMethod]
    public void RequiresMatchingMethodEvidenceForInitializerBranchesOnGetterLines()
    {
        Reject(XElement.Parse(PairedXml));
        using var xml = Open(XElement.Parse(PairedXml));
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(PairedJson));
        Assert.AreEqual((3L, 3L, 6L, 4L), CoverageReport.Read(xml, json));
    }

    [TestMethod]
    [DataRow("Line\":5", "Line\":8")]
    [DataRow("Line\":5", "Line\":6")]
    [DataRow("ctor(System.String)", "ctor(System.Int32)")]
    [DataRow("/src/", "/old/src/")]
    [DataRow("Client.cs", "copy/Client.cs")]
    [DataRow("\"7\":3", "\"7\":4")]
    [DataRow("\"Hits\":1", "\"Hits\":0")]
    [DataRow("\"Path\":1", "\"Path\":0")]
    [DataRow("\"Offset\":30", "\"Offset\":-1")]
    public void RejectsUnexplainedBranchOrMismatchedCompanion(string oldValue, string newValue)
    {
        using var xml = Open(XElement.Parse(PairedXml));
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(PairedJson.Replace(oldValue, newValue, StringComparison.Ordinal)));
        Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(xml, json));
    }

    [TestMethod]
    public void RejectsHitsSwappedBetweenOffsetsWithUnchangedLineTotals()
    {
        var swapped = PairedJson.Replace("\"Hits\":0,\"Offset\":58", "\"Hits\":2,\"Offset\":58", StringComparison.Ordinal)
            .Replace("\"Hits\":2,\"Offset\":121", "\"Hits\":0,\"Offset\":121", StringComparison.Ordinal);
        using var xml = Open(XElement.Parse(PairedXml));
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(swapped));
        Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(xml, json));
    }

    [TestMethod]
    [DataRow("class", "coverage", "100%")]
    [DataRow("method", "coverage", "100%")]
    [DataRow("class", "number", "121")]
    [DataRow("method", "number", "57")]
    [DataRow("class", "number", null)]
    [DataRow("method", "number", null)]
    public void RejectsInconsistentOrMissingOffsetDetails(string level, string attribute, string? value)
    {
        var report = XElement.Parse(PairedXml);
        var first = report.Descendants(level).Elements("lines").Elements("line")
            .Elements("conditions").Elements("condition").First();
        if (value is null)
            first.Remove();
        else
            first.SetAttributeValue(attribute, value);

        using var xml = Open(report);
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(PairedJson));
        Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(xml, json));
    }

    [TestMethod]
    public void RejectsCollectionWithNoHits()
    {
        var report = PairedXml.Replace("covered=\"3\"", "covered=\"0\"", StringComparison.Ordinal)
            .Replace("branches-covered=\"4\"", "branches-covered=\"0\"", StringComparison.Ordinal)
            .Replace("75% (3/4)", "0% (0/4)", StringComparison.Ordinal);
        var xml = XElement.Parse(report);
        foreach (var line in xml.Descendants("line"))
            line.SetAttributeValue("hits", 0);
        foreach (var condition in xml.Descendants("condition"))
            condition.SetAttributeValue("coverage", "0%");
        using var input = Open(xml);
        var noHits = Regex.Replace(
            PairedJson,
            """("(?:Hits|5|6|7)":)\d+""",
            "${1}0",
            RegexOptions.None,
            TimeSpan.FromSeconds(1));
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(noHits));
        Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(input, json));
    }

    [TestMethod]
    public void ChecksCollectedReportWhenSpecified()
    {
        if (Environment.GetEnvironmentVariable("TIEBA_COVERAGE_REPORT") is not { } path)
            return;

        using var input = File.OpenRead(path);
        using var json = File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!, "coverage.json"));
        var counts = CoverageReport.Read(input, json);
        Assert.IsGreaterThan(0L, counts.Lines);
        Assert.IsGreaterThan(0L, counts.Branches);
    }

    private static MemoryStream Open(XElement xml) => new(Encoding.UTF8.GetBytes(xml.ToString()));

    private static void Reject(XElement xml)
    {
        using var input = Open(xml);
        Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(input));
    }
}
