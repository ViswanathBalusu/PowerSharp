using System.Text.Json;
using PowerSharp.Coverage;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tools.Tests.Coverage;

/// <summary>
/// Tests of the coverage gate (T36.11.02, FR-TST-441, FR-TST-442) with fixture reports (Fixtures/CoverageReports) and with
/// generated reports for the boundaries.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CoverageGateTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "CoverageReports", .. parts]);
    }

    private static CoverageTargets RealTargets()
    {
        return CoverageTargets.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Coverage", "coverage-targets.json"));
    }

    private static IReadOnlyList<AssemblyCoverage> Run()
    {
        return CoberturaReport.Read([Fixture("run")]);
    }

    private static IReadOnlyList<AssemblyCoverage> Base()
    {
        return CoberturaReport.Read([Fixture("base")]);
    }

    private static GateOptions Options(int milestone, IReadOnlyList<AssemblyCoverage>? baseline = null, IReadOnlySet<string>? touched = null, string? justification = null)
    {
        return new GateOptions(milestone, baseline, touched, justification);
    }

    private static CoverageTargets Targets(string rules, string enforcedFrom = "M7")
    {
        return CoverageTargets.Parse($$"""
            { "version": 1, "enforcedFrom": "{{enforcedFrom}}", "currentMilestone": "M0", "maxDropPoints": 0.5,
              "targets": [ {{rules}} ] }
            """);
    }

    private static string[] Messages(GateResult result, FindingSeverity severity)
    {
        return [.. result.Findings.Where(f => f.Severity == severity).Select(f => f.Message)];
    }

    // ---- targets (FR-TST-441) ----

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_BeforeEnforcement_MissedTargetsAreWarningsAndTheGatePasses()
    {
        GateResult result = CoverageGate.Evaluate(Run(), RealTargets(), Options(milestone: 3));

        Assert.IsTrue(result.Passed);
        Assert.IsFalse(result.Enforced);
        Assert.AreEqual(0, result.Count(FindingSeverity.Error));
        string[] warnings = Messages(result, FindingSeverity.Warning);
        Assert.IsTrue(warnings.Any(w => w.StartsWith("PowerSharp.Text: lines coverage 80.00% is below the target 85.00% of 'Core libraries (FR-TST-441)'", StringComparison.Ordinal) && w.EndsWith("(reported only; enforced from M7).", StringComparison.Ordinal)), string.Join("\n", warnings));
        Assert.IsTrue(warnings.Any(w => w.StartsWith("PowerSharp.Packaging: no coverage data in the run", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_FromTheEnforcementMilestone_MissedTargetsFailTheGate()
    {
        GateResult result = CoverageGate.Evaluate(Run(), RealTargets(), Options(milestone: 7));

        Assert.IsFalse(result.Passed);
        Assert.IsTrue(result.Enforced);
        string[] errors = Messages(result, FindingSeverity.Error);
        Assert.IsTrue(errors.Any(e => e.StartsWith("PowerSharp.Text: lines coverage 80.00% is below the target 85.00%", StringComparison.Ordinal) && !e.Contains("reported only", StringComparison.Ordinal)), string.Join("\n", errors));
        Assert.IsFalse(errors.Any(e => e.StartsWith("PowerSharp.Primitives:", StringComparison.Ordinal)), "Primitives meets 90% lines and 80% branches");
        Assert.IsFalse(errors.Any(e => e.StartsWith("PowerSharp.Export.Pdf:", StringComparison.Ordinal)), "Export.Pdf meets 80% lines");
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_BranchTarget_IsCheckedSeparately()
    {
        IReadOnlyList<AssemblyCoverage> current = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 95, BranchLines: 10, BranchesCovered: 14));

        GateResult result = CoverageGate.Evaluate(current, Targets("""{ "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 85, "branches": 75 }"""), Options(milestone: 7));

        string error = Messages(result, FindingSeverity.Error).Single();
        StringAssert.Contains(error, "branches coverage 70.00% is below the target 75.00%");
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_ExactlyOnTheTarget_Passes()
    {
        IReadOnlyList<AssemblyCoverage> current = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 200, 170));

        GateResult result = CoverageGate.Evaluate(current, Targets("""{ "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 85 }"""), Options(milestone: 7));

        Assert.IsTrue(result.Passed);
        Assert.AreEqual(0, result.Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_WildcardRule_ChecksEveryMatchingAssemblyAndMissingNamesAreFindings()
    {
        IReadOnlyList<AssemblyCoverage> current = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Export.Pdf", 10, 9), new FakeAssembly("PowerSharp.Export.Svg", 10, 7));
        CoverageTargets targets = Targets("""{ "name": "exporters", "assemblies": ["PowerSharp.Export.*", "PowerSharp.Import.*", "PowerSharp.Export.Xps"], "lines": 80 }""");

        GateResult result = CoverageGate.Evaluate(current, targets, Options(milestone: 7));

        string[] errors = Messages(result, FindingSeverity.Error);
        Assert.AreEqual(2, errors.Length, string.Join("\n", errors));
        Assert.IsTrue(errors.Any(e => e.StartsWith("PowerSharp.Export.Svg: lines coverage 70.00%", StringComparison.Ordinal)));
        Assert.IsTrue(errors.Any(e => e.StartsWith("PowerSharp.Export.Xps: no coverage data", StringComparison.Ordinal)), "the wildcard Import.* may match nothing, the literal Export.Xps may not");
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_AssemblyWithoutBranches_HasNoBranchFinding()
    {
        IReadOnlyList<AssemblyCoverage> current = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 10, 10));

        GateResult result = CoverageGate.Evaluate(current, Targets("""{ "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 85, "branches": 75 }"""), Options(milestone: 7));

        Assert.AreEqual(0, result.Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_OverallTarget_CountsOnlyTheIncludedAssemblies()
    {
        // The tool assembly with 0% must not pull the product total below 85%.
        IReadOnlyList<AssemblyCoverage> good = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 90), new FakeAssembly("powersharp-reports", 100, 0));
        IReadOnlyList<AssemblyCoverage> bad = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 80), new FakeAssembly("PowerSharp", 100, 80));
        var targets = CoverageTargets.Parse("""
            { "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0",
              "overall": { "include": ["PowerSharp", "PowerSharp.*"], "lines": 85 } }
            """);

        GateResult passes = CoverageGate.Evaluate(good, targets, Options(milestone: 7));
        GateResult fails = CoverageGate.Evaluate(bad, targets, Options(milestone: 7));

        Assert.IsTrue(passes.Passed);
        Assert.AreEqual(90.0, passes.Overall!.LinePercent!.Value, 1e-9);
        StringAssert.Contains(Messages(fails, FindingSeverity.Error).Single(), "(overall): line coverage 80.00% is below the overall target 85.00%");
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Evaluate_OverallTargetWithNoProductAssembly_IsAFinding()
    {
        var targets = CoverageTargets.Parse("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "overall": { "include": ["PowerSharp.*"], "lines": 85 } }""");

        GateResult result = CoverageGate.Evaluate(CoberturaBuilder.Read(new FakeAssembly("other", 1, 1)), targets, Options(milestone: 7));

        Assert.IsFalse(result.Passed);
        StringAssert.Contains(result.Findings.Single().Message, "no product assembly");
    }

    // ---- drop against the base branch (FR-TST-442) ----

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Evaluate_DropOfMoreThanHalfAPoint_FailsEvenBeforeTargetsAreEnforced()
    {
        GateResult result = CoverageGate.Evaluate(Run(), RealTargets(), Options(milestone: 0, Base()));

        Assert.IsFalse(result.Passed);
        string[] errors = Messages(result, FindingSeverity.Error);
        Assert.AreEqual(2, errors.Length, string.Join("\n", errors));
        StringAssert.Contains(errors.Single(e => e.StartsWith("PowerSharp.Text:", StringComparison.Ordinal)), "line coverage fell from 81.00% to 80.00% (1.00 points; at most 0.50 are allowed)");
        StringAssert.Contains(errors.Single(e => e.StartsWith("PowerSharp.Export.Pdf:", StringComparison.Ordinal)), "fell from 92.00% to 90.00%");
        StringAssert.Contains(errors[0], "Coverage-Justification: <reason>");
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Evaluate_OnlyTouchedAssembliesAreCompared()
    {
        GateResult result = CoverageGate.Evaluate(Run(), RealTargets(), Options(milestone: 0, Base(), touched: new HashSet<string>(["PowerSharp.Text"], StringComparer.OrdinalIgnoreCase)));

        string error = Messages(result, FindingSeverity.Error).Single();
        StringAssert.StartsWith(error, "PowerSharp.Text:");
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Evaluate_DropWithJustification_PassesAndRecordsTheReason()
    {
        GateResult result = CoverageGate.Evaluate(Run(), RealTargets(), Options(milestone: 0, Base(), justification: "removed the legacy path, tests went with it"));

        Assert.IsTrue(result.Passed);
        GateFinding[] justified = [.. result.Findings.Where(f => f.Kind == "dropped-justified")];
        Assert.AreEqual(2, justified.Length);
        Assert.IsTrue(justified.All(f => f.Severity == FindingSeverity.Info && f.Message.EndsWith("Justified in the description: removed the legacy path, tests went with it", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Evaluate_DropOfExactlyHalfAPoint_IsAllowedAndMoreIsNot()
    {
        CoverageTargets targets = Targets("""{ "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 1 }""");
        IReadOnlyList<AssemblyCoverage> baseline = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 200, 170));

        GateResult half = CoverageGate.Evaluate(CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 200, 169)), targets, Options(0, baseline));
        GateResult more = CoverageGate.Evaluate(CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 200, 168)), targets, Options(0, baseline));

        Assert.IsTrue(half.Passed, "170/200 = 85.0%, 169/200 = 84.5%: exactly 0.5 points");
        Assert.AreEqual(0, half.Findings.Count);
        Assert.IsFalse(more.Passed, "168/200 = 84.0%: 1.0 points");
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Evaluate_CoverageThatRisesOrStays_HasNoFinding()
    {
        CoverageTargets targets = Targets("""{ "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 1 }""");
        IReadOnlyList<AssemblyCoverage> baseline = CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 70));

        GateResult result = CoverageGate.Evaluate(CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 90)), targets, Options(0, baseline));

        Assert.AreEqual(0, result.Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Evaluate_AssemblyThatIsNewInThisRun_IsNotCompared()
    {
        CoverageTargets targets = Targets("""{ "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 1 }""");

        GateResult result = CoverageGate.Evaluate(CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 10)), targets, Options(0, CoberturaBuilder.Read(new FakeAssembly("Other", 10, 10)), touched: new HashSet<string>(["PowerSharp.Text"], StringComparer.OrdinalIgnoreCase)));

        Assert.AreEqual(0, result.Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void Evaluate_AssemblyThatDisappearedFromTheRun_IsAWarningNotAnError()
    {
        CoverageTargets targets = Targets("""{ "name": "t", "assemblies": ["PowerSharp.Text"], "lines": 1 }""");

        GateResult result = CoverageGate.Evaluate(CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 10)), targets, Options(0, CoberturaBuilder.Read(new FakeAssembly("PowerSharp.Text", 100, 10), new FakeAssembly("PowerSharp.Gone", 10, 10))));

        Assert.IsTrue(result.Passed);
        StringAssert.Contains(Messages(result, FindingSeverity.Warning).Single(), "PowerSharp.Gone: covered on the base branch but missing from this run");
    }

    // ---- the description of the pull request and the changed files ----

    [TestMethod]
    [Requirement("FR-TST-442")]
    [DataRow("Coverage-Justification: removed dead code", "removed dead code")]
    [DataRow("Summary\n\n- coverage-justification:   dropped with the old parser  \nmore", "dropped with the old parser")]
    [DataRow("* Coverage-Justification: x", "x")]
    [DataRow("<!-- Coverage-Justification: only a hint -->\nCoverage-Justification: real reason", "real reason")]
    [DataRow("Coverage-Justification: n/a\nCoverage-Justification: second line counts", "second line counts")]
    [DataRow("Coverage-Justification:", null)]
    [DataRow("Coverage-Justification: <reason>", null)]
    [DataRow("Coverage-Justification: none", null)]
    [DataRow("Coverage-Justification: -", null)]
    [DataRow("<!--\nCoverage-Justification: commented out\n-->", null)]
    [DataRow("See Coverage-Justification: in the text", null)]
    [DataRow("", null)]
    [DataRow(null, null)]
    public void ReadJustification_Description_FindsTheReasonLine(string? description, string? expected)
    {
        Assert.AreEqual(expected, CoverageGate.ReadJustification(description));
    }

    [TestMethod]
    [Requirement("FR-TST-442")]
    public void ReadTouchedAssemblies_NameOnlyAndNameStatusLines_MapPathsToAssemblies()
    {
        string[] lines =
        [
            "src/PowerSharp.Text/Layout/Run.cs",
            "M\tsrc/PowerSharp.Export.Pdf/Writer.cs",
            "A\ttests/PowerSharp.Imaging.Tests/DecoderTests.cs",
            "R087\tsrc/PowerSharp.Old/A.cs\tsrc/PowerSharp.New/A.cs",
            "docs/spec/36-testing-conformance.md",
            "src/Loose.cs",
            "tests/Fixtures/x.txt",
            "\"src/PowerSharp.Quoted/B.cs\"",
            string.Empty,
        ];

        IReadOnlySet<string> touched = CoverageGate.ReadTouchedAssemblies(lines);

        Assert.AreEqual("PowerSharp.Export.Pdf|PowerSharp.Imaging|PowerSharp.New|PowerSharp.Old|PowerSharp.Quoted|PowerSharp.Text", string.Join("|", touched.Order(StringComparer.Ordinal)));
        Assert.IsTrue(touched.Contains("powersharp.text"), "assembly names are compared without regard to case");
    }

    // ---- reports ----

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void RenderMarkdown_FixtureRunAgainstBase_MatchesTheGoldenFile()
    {
        CoverageTargets targets = RealTargets();
        GateResult result = CoverageGate.Evaluate(Run(), targets, Options(milestone: 3, Base()));

        Snapshot.Match(CoverageGate.RenderMarkdown(result, targets), extension: ".md");
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void RenderJson_FixtureRunAgainstBase_MatchesTheGoldenFile()
    {
        CoverageTargets targets = RealTargets();
        GateResult result = CoverageGate.Evaluate(Run(), targets, Options(milestone: 3, Base()));

        Snapshot.Match(CoverageGate.RenderJson(result, targets), extension: ".json");
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void RenderJson_Result_HasTheDocumentedShape()
    {
        CoverageTargets targets = RealTargets();
        GateResult result = CoverageGate.Evaluate(Run(), targets, Options(milestone: 7, Base()));

        using var document = JsonDocument.Parse(CoverageGate.RenderJson(result, targets));
        JsonElement root = document.RootElement;

        Assert.AreEqual(CoverageGate.Schema, root.GetProperty("schema").GetString());
        Assert.IsFalse(root.GetProperty("passed").GetBoolean());
        Assert.IsTrue(root.GetProperty("enforced").GetBoolean());
        JsonElement text = root.GetProperty("assemblies").EnumerateArray().Single(a => a.GetProperty("name").GetString() == "PowerSharp.Text");
        Assert.AreEqual(80.0, text.GetProperty("linePercent").GetDouble(), 1e-9);
        Assert.AreEqual(85.0, text.GetProperty("lineTarget").GetDouble(), 1e-9);
        Assert.AreEqual(81.0, text.GetProperty("baseLinePercent").GetDouble(), 1e-9);
        Assert.IsTrue(root.GetProperty("findings").GetArrayLength() > 0);
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void Render_TwiceFromTheSameInputs_IsByteIdentical()
    {
        CoverageTargets targets = RealTargets();

        GateResult first = CoverageGate.Evaluate(Run(), targets, Options(milestone: 3, Base()));
        GateResult second = CoverageGate.Evaluate(Run(), targets, Options(milestone: 3, Base()));

        Assert.AreEqual(CoverageGate.RenderMarkdown(first, targets), CoverageGate.RenderMarkdown(second, targets));
        Assert.AreEqual(CoverageGate.RenderJson(first, targets), CoverageGate.RenderJson(second, targets));
    }
}
