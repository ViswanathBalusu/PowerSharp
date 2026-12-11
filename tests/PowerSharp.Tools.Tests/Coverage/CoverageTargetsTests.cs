using PowerSharp.Coverage;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Coverage;

/// <summary>Tests of eng/coverage-targets.json and of its reader (T36.11.02, FR-TST-441, FR-TST-442).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CoverageTargetsTests
{
    private static string RealFile => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Coverage", "coverage-targets.json");

    private static CoverageRule RuleOf(CoverageTargets targets, string assembly)
    {
        return targets.Rules.Single(r => r.Assemblies.Contains(assembly, StringComparer.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Load_CommittedFile_HoldsTheTargetsOfFrTst441()
    {
        var targets = CoverageTargets.Load(RealFile);

        foreach (string assembly in new[] { "PowerSharp.Primitives", "PowerSharp.Packaging" })
        {
            Assert.AreEqual(90.0, RuleOf(targets, assembly).Lines, assembly);
            Assert.AreEqual(80.0, RuleOf(targets, assembly).Branches, assembly);
        }

        foreach (string assembly in new[] { "PowerSharp", "PowerSharp.Graphics", "PowerSharp.Text", "PowerSharp.Imaging", "PowerSharp.Rendering" })
        {
            Assert.AreEqual(85.0, RuleOf(targets, assembly).Lines, assembly);
            Assert.AreEqual(75.0, RuleOf(targets, assembly).Branches, assembly);
        }

        CoverageRule exporters = RuleOf(targets, "PowerSharp.Export.*");
        Assert.AreEqual(80.0, exporters.Lines);
        Assert.IsNull(exporters.Branches);
        CollectionAssert.Contains(exporters.Assemblies.ToArray(), "PowerSharp.Import.*");
        Assert.AreEqual(85.0, targets.Overall!.Lines);
    }

    [TestMethod]
    [Requirement("FR-TST-441")]
    public void Load_CommittedFile_EnforcesFromM7AndAllowsHalfAPointDrop()
    {
        var targets = CoverageTargets.Load(RealFile);

        Assert.AreEqual(7, targets.EnforcedFrom);
        Assert.IsFalse(targets.IsEnforced(6));
        Assert.IsTrue(targets.IsEnforced(7));
        Assert.AreEqual(0.5, targets.MaxDropPoints);
        Assert.IsTrue(targets.CurrentMilestone is >= 0 and <= 7);
    }

    [TestMethod]
    public void Parse_MinimalFile_UsesTheDefaultDrop()
    {
        var targets = CoverageTargets.Parse("""
            { "version": 1, "enforcedFrom": "M3", "currentMilestone": "M1",
              "targets": [ { "name": "x", "assemblies": ["A"], "branches": 50 } ] }
            """);

        Assert.AreEqual(0.5, targets.MaxDropPoints);
        Assert.IsNull(targets.Overall);
        Assert.IsNull(targets.Rules[0].Lines);
        Assert.AreEqual(50.0, targets.Rules[0].Branches);
    }

    [TestMethod]
    [DataRow("[]", "top level")]
    [DataRow("{", "not valid JSON")]
    [DataRow("""{ "version": 2, "enforcedFrom": "M7", "currentMilestone": "M0", "overall": { "include": ["A"], "lines": 1 } }""", "'version' must be 1")]
    [DataRow("""{ "version": 1, "currentMilestone": "M0", "overall": { "include": ["A"], "lines": 1 } }""", "'enforcedFrom'")]
    [DataRow("""{ "version": 1, "enforcedFrom": "later", "currentMilestone": "M0", "overall": { "include": ["A"], "lines": 1 } }""", "'enforcedFrom'")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0" }""", "no target")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "maxDropPoints": -1, "overall": { "include": ["A"], "lines": 1 } }""", "maxDropPoints")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "overall": { "include": ["A"], "lines": 101 } }""", "overall.lines")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "overall": { "include": [], "lines": 1 } }""", "must not be empty")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "targets": [ { "assemblies": ["A"], "lines": 1 } ] }""", "needs a 'name'")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "targets": [ { "name": "x", "assemblies": ["A"] } ] }""", "'lines', 'branches' or both")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "targets": [ { "name": "x", "lines": 1 } ] }""", "'assemblies'")]
    [DataRow("""{ "version": 1, "enforcedFrom": "M7", "currentMilestone": "M0", "targets": {} }""", "must be an array")]
    public void Parse_BadFile_ThrowsAndSaysWhat(string json, string expected)
    {
        CoverageTargetsException ex = Assert.Throws<CoverageTargetsException>(() => CoverageTargets.Parse(json));

        StringAssert.Contains(ex.Message, expected);
    }

    [TestMethod]
    public void Load_MissingFile_Throws()
    {
        using TestTempDirectory temp = new();

        CoverageTargetsException ex = Assert.Throws<CoverageTargetsException>(() => CoverageTargets.Load(temp.GetPath("missing.json")));

        StringAssert.Contains(ex.Message, "does not exist");
    }

    [TestMethod]
    public void Load_BadFile_NamesThePath()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllText("bad.json", "{}");

        CoverageTargetsException ex = Assert.Throws<CoverageTargetsException>(() => CoverageTargets.Load(path));

        StringAssert.Contains(ex.Message, "bad.json");
    }
}
