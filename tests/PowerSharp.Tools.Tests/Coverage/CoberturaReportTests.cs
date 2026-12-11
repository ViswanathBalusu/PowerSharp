using System.Text;
using PowerSharp.Coverage;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Coverage;

/// <summary>Tests of the Cobertura reader that totals line and branch coverage per assembly (T36.11.02, FR-TST-440, FR-TST-441).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CoberturaReportTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "CoverageReports", .. parts]);
    }

    private static AssemblyCoverage Find(IReadOnlyList<AssemblyCoverage> assemblies, string name)
    {
        return assemblies.Single(a => string.Equals(a.Name, name, StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Read_FixtureFile_TotalsLinesAndBranchesPerAssembly()
    {
        IReadOnlyList<AssemblyCoverage> assemblies = CoberturaReport.Read([Fixture("run", "PowerSharp.Primitives.Tests.cobertura.xml")]);

        Assert.AreEqual("powersharp-reports|PowerSharp.Export.Pdf|PowerSharp.Primitives", string.Join("|", assemblies.Select(a => a.Name)));
        AssemblyCoverage primitives = Find(assemblies, "PowerSharp.Primitives");
        Assert.AreEqual(92, primitives.LinesCovered);
        Assert.AreEqual(100, primitives.LinesValid);
        Assert.AreEqual(92.0, primitives.LinePercent!.Value, 1e-9);
        Assert.AreEqual(34, primitives.BranchesCovered);
        Assert.AreEqual(40, primitives.BranchesValid);
        Assert.AreEqual(85.0, primitives.BranchPercent!.Value, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void Read_ClassAndMethodLines_AreNotCountedTwice()
    {
        // The fixture repeats every line under the method and under the class, as Microsoft code coverage does.
        AssemblyCoverage pdf = Find(CoberturaReport.Read([Fixture("run", "PowerSharp.Primitives.Tests.cobertura.xml")]), "PowerSharp.Export.Pdf");

        Assert.AreEqual(50, pdf.LinesValid);
        Assert.AreEqual(45, pdf.LinesCovered);
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Read_DirectoryWithReportsOfSeveralTestProjects_MergesTheSameAssembly()
    {
        IReadOnlyList<AssemblyCoverage> assemblies = CoberturaReport.Read([Fixture("run")]);

        AssemblyCoverage text = Find(assemblies, "PowerSharp.Text");

        // One test project hits lines 1-60, the other lines 41-80: the union is 80 of 100 lines.
        Assert.AreEqual(80, text.LinesCovered);
        Assert.AreEqual(100, text.LinesValid);
        Assert.AreEqual(32, text.BranchesCovered);
        Assert.AreEqual(40, text.BranchesValid);
        Assert.AreEqual(4, assemblies.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Read_SameInputsInAnyOrder_GiveTheSameResult()
    {
        IReadOnlyList<AssemblyCoverage> forward = CoberturaReport.Read([Fixture("run", "PowerSharp.Text.Tests.cobertura.xml"), Fixture("run", "PowerSharp.Rendering.Tests.cobertura.xml")]);
        IReadOnlyList<AssemblyCoverage> backward = CoberturaReport.Read([Fixture("run", "PowerSharp.Rendering.Tests.cobertura.xml"), Fixture("run", "PowerSharp.Text.Tests.cobertura.xml")]);

        CollectionAssert.AreEqual(forward.ToArray(), backward.ToArray());
    }

    [TestMethod]
    public void Read_AssemblyNames_AreComparedWithoutCase()
    {
        string a = CoberturaBuilder.Report(new FakeAssembly("PowerSharp.Text", 10, 5));
        string b = CoberturaBuilder.Report(new FakeAssembly("powersharp.text", 10, 5));
        using TestTempDirectory temp = new();
        temp.WriteAllText("a.cobertura.xml", a);
        temp.WriteAllText("b.cobertura.xml", b);

        IReadOnlyList<AssemblyCoverage> assemblies = CoberturaReport.Read([temp.Path]);

        Assert.AreEqual(1, assemblies.Count);
        Assert.AreEqual("PowerSharp.Text", assemblies[0].Name);
        Assert.AreEqual(20, assemblies[0].LinesValid, "the two spellings are one assembly; their source files differ, so their lines add up");
    }

    [TestMethod]
    public void Read_ClassWithoutClassLines_UsesTheMethodLines()
    {
        const string Xml = """
            <coverage><packages><package name="A"><classes>
              <class name="A.X" filename="x.cs"><methods><method name="M" signature="()"><lines>
                <line number="1" hits="2" branch="False" />
                <line number="2" hits="0" branch="True" condition-coverage="50% (1/2)" />
              </lines></method></methods></class>
            </classes></package></packages></coverage>
            """;

        AssemblyCoverage a = CoberturaReport.Read(new MemoryStream(Encoding.UTF8.GetBytes(Xml))).Single();

        Assert.AreEqual(2, a.LinesValid);
        Assert.AreEqual(1, a.LinesCovered);
        Assert.AreEqual(1, a.BranchesCovered);
        Assert.AreEqual(2, a.BranchesValid);
    }

    [TestMethod]
    public void Read_AssemblyWithoutLinesOrBranches_HasNoPercentage()
    {
        AssemblyCoverage a = CoberturaBuilder.Read(new FakeAssembly("Empty", 0, 0)).Single();

        Assert.IsNull(a.LinePercent);
        Assert.IsNull(a.BranchPercent);
    }

    [TestMethod]
    public void Total_PatternsSumTheMatchingAssemblies()
    {
        IReadOnlyList<AssemblyCoverage> assemblies = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 80), new FakeAssembly("PowerSharp", 50, 50), new FakeAssembly("tool", 10, 0));

        AssemblyCoverage total = CoberturaReport.Total(assemblies, ["PowerSharp", "PowerSharp.*"])!;

        Assert.AreEqual(150, total.LinesValid);
        Assert.AreEqual(130, total.LinesCovered);
        Assert.IsNull(CoberturaReport.Total(assemblies, ["Nothing.*"]));
    }

    [TestMethod]
    public void Read_BadInput_ThrowsCoverageFormatException()
    {
        using TestTempDirectory temp = new();
        string broken = temp.WriteAllText("broken.cobertura.xml", "<coverage><packages>");
        string wrongRoot = temp.WriteAllText("wrong.cobertura.xml", "<html />");
        string noName = temp.WriteAllText("noname.cobertura.xml", "<coverage><packages><package /></packages></coverage>");
        using TestTempDirectory empty = new();

        StringAssert.Contains(Assert.Throws<CoverageFormatException>(() => CoberturaReport.Read([broken])).Message, "not valid XML");
        StringAssert.Contains(Assert.Throws<CoverageFormatException>(() => CoberturaReport.Read([wrongRoot])).Message, "not a Cobertura report");
        StringAssert.Contains(Assert.Throws<CoverageFormatException>(() => CoberturaReport.Read([noName])).Message, "package without a name");
        StringAssert.Contains(Assert.Throws<CoverageFormatException>(() => CoberturaReport.Read([temp.GetPath("missing")])).Message, "does not exist");
        StringAssert.Contains(Assert.Throws<CoverageFormatException>(() => CoberturaReport.Read([empty.Path])).Message, "no Cobertura report");
    }

    [TestMethod]
    public void Read_ReportWithDoctype_IsRejected()
    {
        const string Xml = "<!DOCTYPE coverage [<!ENTITY x \"y\">]><coverage><packages /></coverage>";

        Assert.Throws<CoverageFormatException>(() => CoberturaReport.Read(new MemoryStream(Encoding.UTF8.GetBytes(Xml))));
    }

    [TestMethod]
    [DataRow("PowerSharp.Export.*", "PowerSharp.Export.Pdf", true)]
    [DataRow("PowerSharp.Export.*", "powersharp.export.pdf", true)]
    [DataRow("PowerSharp.Export.*", "PowerSharp.Exporter", false)]
    [DataRow("PowerSharp", "PowerSharp.Text", false)]
    [DataRow("PowerSharp.*", "PowerSharp", false)]
    [DataRow("*.Tests", "PowerSharp.Text.Tests", true)]
    [DataRow("*", "Anything", true)]
    [DataRow("P*S*p", "PowerSharp", true)]
    public void Glob_IsMatch_MatchesWholeNamesWithWildcards(string pattern, string name, bool expected)
    {
        Assert.AreEqual(expected, Glob.IsMatch(pattern, name));
    }
}
