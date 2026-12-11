using PowerSharp.Coverage;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.RequirementCoverage;

/// <summary>Tests of the metadata scan for [Requirement] attributes of test assemblies (T36.11.03, FR-TST-012, FR-TST-443).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RequirementScannerTests
{
    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Scan_FixtureAssembly_FindsClassMethodNestedAndCustomAttributes()
    {
        using TestTempDirectory temp = new();
        string path = FixtureAssembly.Write(temp.Path);

        AssemblyScan scan = RequirementScanner.Scan(path);

        Assert.AreEqual("Fixture.Tests", scan.Assembly);
        string[] actual = [.. scan.Tests.Select(t => t.Name + " => " + string.Join(",", t.Ids))];
        Assert.AreEqual("Fixture.Tests.AlphaTests+Inner.NestedTest => FR-AAA-001|Fixture.Tests.AlphaTests.Test1 => FR-AAA-001|Fixture.Tests.AlphaTests.Test2 => FR-AAA-001,FR-AAA-003,FR-ZZZ-999|Fixture.Tests.BetaTests.AnnotatedHelper => NFR-BBB-001|Fixture.Tests.BetaTests.Custom => FR-AAA-003", string.Join("|", actual));
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Scan_FixtureAssembly_CountsEveryTestMethodAndOnlyTestMethods()
    {
        using TestTempDirectory temp = new();

        AssemblyScan scan = RequirementScanner.Scan(FixtureAssembly.Write(temp.Path));

        // Test1, Test2, NestedTest, Uncovered and Custom (derived attribute) are tests; Helper and AnnotatedHelper are not.
        Assert.AreEqual(5, scan.TestCount);
        Assert.IsTrue(scan.Tests.Single(t => t.Name.EndsWith("AnnotatedHelper", StringComparison.Ordinal)).IsTest is false);
        Assert.IsTrue(scan.Tests.Single(t => t.Name.EndsWith("Custom", StringComparison.Ordinal)).IsTest);
    }

    [TestMethod]
    [Requirement("FR-TST-012")]
    public void Scan_ClassLevelId_DoesNotReachMethodsThatAreNotTests()
    {
        using TestTempDirectory temp = new();

        AssemblyScan scan = RequirementScanner.Scan(FixtureAssembly.Write(temp.Path));

        Assert.IsFalse(scan.Tests.Any(t => t.Name.EndsWith(".Helper", StringComparison.Ordinal)));
        Assert.IsFalse(scan.Tests.Any(t => t.Name.EndsWith(".Uncovered", StringComparison.Ordinal)), "a test without any ID is not listed");
    }

    [TestMethod]
    [Requirement("FR-TST-012")]
    public void Scan_RealTestAssembly_FindsTheRequirementsOfThisProject()
    {
        string path = typeof(RequirementScannerTests).Assembly.Location;

        AssemblyScan scan = RequirementScanner.Scan(path);

        Assert.AreEqual("PowerSharp.Tools.Tests", scan.Assembly);
        ScannedTest own = scan.Tests.Single(t => t.Name == "PowerSharp.Tools.Tests.RequirementCoverage.RequirementScannerTests.Scan_RealTestAssembly_FindsTheRequirementsOfThisProject");
        Assert.AreEqual("FR-TST-012", string.Join("|", own.Ids));
        Assert.IsTrue(scan.Tests.Any(t => t.Ids.Contains("FR-TST-444", StringComparer.Ordinal) && t.Name.Contains("CoverageSettingsTests", StringComparison.Ordinal)));
        Assert.IsTrue(scan.TestCount >= scan.Tests.Count(t => t.IsTest));
    }

    [TestMethod]
    [Requirement("FR-TST-443")]
    public void Scan_AssemblyWithoutRequirements_IsEmpty()
    {
        AssemblyScan scan = RequirementScanner.Scan(typeof(object).Assembly.Location);

        Assert.AreEqual(0, scan.Tests.Count);
        Assert.AreEqual(0, scan.TestCount);
    }

    [TestMethod]
    public void Scan_NotAnAssembly_Throws()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllText("plain.dll", "this is not a PE file");

        AssemblyFormatException ex = Assert.Throws<AssemblyFormatException>(() => RequirementScanner.Scan(path));

        StringAssert.Contains(ex.Message, "not a managed assembly");
    }

    [TestMethod]
    public void FindAssemblies_Directory_FindsByPatternAndSkipsBuildIntermediates()
    {
        using TestTempDirectory temp = new();
        string a = FixtureAssembly.Write(temp.GetPath("tests", "A.Tests", "bin", "Release"), "A.Tests.dll");
        string b = FixtureAssembly.Write(temp.GetPath("tests", "B.Tests", "bin", "Release"), "B.Tests.dll");
        _ = FixtureAssembly.Write(temp.GetPath("tests", "A.Tests", "obj", "Release"), "A.Tests.dll");
        _ = FixtureAssembly.Write(temp.GetPath("tests", "Helper", "bin"), "Helper.dll");

        IReadOnlyList<string> found = RequirementScanner.FindAssemblies([temp.GetPath("tests")], "*.Tests.dll");

        CollectionAssert.AreEqual(new[] { a, b }.Select(Path.GetFullPath).Order(StringComparer.Ordinal).ToArray(), found.ToArray());
    }

    [TestMethod]
    public void FindAssemblies_FileIsTakenAsIs_AndMissingPathThrows()
    {
        using TestTempDirectory temp = new();
        string path = FixtureAssembly.Write(temp.Path, "Odd.name.dll");

        CollectionAssert.AreEqual(new[] { Path.GetFullPath(path) }, RequirementScanner.FindAssemblies([path], "*.Tests.dll").ToArray());
        Assert.Throws<AssemblyFormatException>(() => RequirementScanner.FindAssemblies([temp.GetPath("missing")], "*.Tests.dll"));
    }
}
