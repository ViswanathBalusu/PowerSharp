// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.ThrowSites;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Report before throw (FR-DIA-112, T05.06.03): a method of a shipped assembly that creates a <c>PowerSharpException</c> also calls
/// <c>DiagnosticsReporter.ReportAndThrow</c> (or <c>ThrowLimitExceeded</c>), so that collected diagnostics and telemetry show the failure. The
/// sites that have no reporter in scope yet are listed with their reasons in <c>eng/throw-site-allowlist.txt</c>. The scan is in
/// <c>ThrowSites/ThrowSiteScans.cs</c>; the second half of this class proves that it flags a direct throw, in every shape that a throw takes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-112")]
public sealed class ThrowSiteTests
{
    private static readonly Lazy<ThrowSiteFacts> s_fixture = new(ThrowSiteFixture.Build);

    private static readonly Lazy<IReadOnlyList<ThrowSiteFacts>> s_shipped = new(ReadShippedAssemblies);

    private static IReadOnlyList<ThrowSiteFacts> ReadShippedAssemblies()
    {
        return
        [
            .. RepositoryReader.ReadCompiledAssemblies()
                .Select(static assembly => ThrowSiteScans.Read(File.ReadAllBytes(assembly.Path), assembly.Path)),
        ];
    }

    private static IReadOnlyList<ThrowSiteAllowEntry> ReadAllowList()
    {
        return ThrowSiteScans.ParseAllowList(File.ReadAllText(Path.Combine(RepositoryReader.Root, ThrowSiteScans.AllowListPath)));
    }

    private static IReadOnlyList<string> CheckFixture(string allowList)
    {
        return ThrowSiteScans.Check([s_fixture.Value], ThrowSiteScans.ParseAllowList(allowList));
    }

    // ------------------------------------------------------------------ the shipped assemblies

    [TestMethod]
    public void ShippedAssemblies_ConstructNoExceptionOutsideTheHelperOrTheAllowList()
    {
        IReadOnlyList<string> violations = ThrowSiteScans.Check(s_shipped.Value, ReadAllowList());

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void ShippedAssemblies_ScanSeesThePrimitivesAndTheDerivedTypesOfOtherAssemblies()
    {
        // A scan that reads nothing passes everything. The library assembly must be there, with the helper, and a site in another assembly
        // that derives from the base exception (across assemblies) must be found, which is what the allow-list entries rely on.
        ThrowSiteFacts primitives = s_shipped.Value.Single(static facts => facts.AssemblyName == "PowerSharp.Primitives");
        Assert.IsTrue(primitives.Bases.ContainsKey(ThrowSiteScans.RootExceptionType));
        Assert.IsTrue(primitives.Methods.Any(static method => method.Reports), "No method of the Primitives assembly calls a report-before-throw helper.");

        IReadOnlyList<ThrowSite> unreported = ThrowSiteScans.FindUnreported(s_shipped.Value);
        Assert.IsTrue(
            unreported.Any(static site => site.Assembly != "PowerSharp.Primitives"),
            "The scan found no throw site outside Primitives; either every site reports (then empty the allow-list) or the scan reads too little.");
    }

    [TestMethod]
    public void AllowList_ParsesAndEveryEntryHasAReason()
    {
        IReadOnlyList<ThrowSiteAllowEntry> entries = ReadAllowList();

        Assert.IsNotEmpty(entries);
        Assert.IsTrue(entries.All(static entry => entry.Reason.Length > 10), "Every entry says why the site has no reporter.");
        Assert.AreEqual(entries.Count, entries.Select(static entry => (entry.Type, entry.Method)).Distinct().Count(), "An entry is listed twice.");
    }

    // ------------------------------------------------------------------ the scan flags what it must

    [TestMethod]
    public void Fixture_DirectThrowOfADerivedException_IsFlagged()
    {
        IReadOnlyList<string> violations = CheckFixture(string.Empty);

        Assert.IsTrue(violations.Any(static text => text.Contains("Fixture.Direct::ThrowDerived constructs Fixture.CustomException", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Fixture_DirectThrowOfTheBaseException_IsFlagged()
    {
        IReadOnlyList<string> violations = CheckFixture(string.Empty);

        Assert.IsTrue(violations.Any(static text => text.Contains("Fixture.Direct::ThrowBase constructs " + ThrowSiteScans.RootExceptionType, StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Fixture_ViolationMessage_NamesAssemblyMethodRuleAndAllowList()
    {
        string message = CheckFixture(string.Empty).Single(static text => text.Contains("Fixture.Direct::ThrowDerived", StringComparison.Ordinal));

        Assert.StartsWith("Fixture.ThrowSites: Fixture.Direct::ThrowDerived", message);
        Assert.Contains("ReportAndThrow", message);
        Assert.Contains("FR-DIA-112", message);
        Assert.Contains(ThrowSiteScans.AllowListPath, message);
    }

    [TestMethod]
    public void Fixture_MethodThatCallsAHelperOfTheReporter_IsNotFlagged()
    {
        IReadOnlyList<string> violations = CheckFixture(string.Empty);

        Assert.IsFalse(violations.Any(static text => text.Contains("Fixture.Reported::ReportThenThrow", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
        Assert.IsFalse(violations.Any(static text => text.Contains("Fixture.Reported::ThrowLimit", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Fixture_MethodThatCallsAnotherMethodOfTheReporter_IsStillFlagged()
    {
        IReadOnlyList<string> violations = CheckFixture(string.Empty);

        Assert.IsTrue(violations.Any(static text => text.Contains("Fixture.NotAHelper::ReportOnly", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Fixture_FrameworkException_IsNotFlagged()
    {
        IReadOnlyList<string> violations = CheckFixture(string.Empty);

        Assert.IsFalse(violations.Any(static text => text.Contains("Fixture.Framework", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Fixture_LambdaAndStateMachine_AreNamedByTheMethodThatOwnsThem()
    {
        IReadOnlyList<ThrowSite> sites = ThrowSiteScans.FindUnreported([s_fixture.Value]);

        Assert.IsTrue(sites.Any(static site => site.Name == "Fixture.Owner::Run"), "The lambda of Run is not named by Run: " + string.Join(", ", sites.Select(static site => site.Name)));
        Assert.IsTrue(sites.Any(static site => site.Name == "Fixture.Owner::Load"), "The state machine of Load is not named by Load: " + string.Join(", ", sites.Select(static site => site.Name)));
    }

    [TestMethod]
    public void Fixture_EverySiteWithoutAReporter_IsFlaggedExactlyOnce()
    {
        string[] names = [.. ThrowSiteScans.FindUnreported([s_fixture.Value]).Select(static site => site.Name)];

        string[] expected =
        [
            "Fixture.AllowedMethod::Allowed",
            "Fixture.AllowedMethod::NotAllowed",
            "Fixture.AllowedType::One",
            "Fixture.AllowedType::Two",
            "Fixture.Direct::ThrowBase",
            "Fixture.Direct::ThrowDerived",
            "Fixture.NotAHelper::ReportOnly",
            "Fixture.Owner::Load",
            "Fixture.Owner::Run",
        ];
        CollectionAssert.AreEqual(expected, names);
    }

    // ------------------------------------------------------------------ the allow-list

    [TestMethod]
    public void AllowList_EntryForAType_CoversEveryMethodOfTheType()
    {
        IReadOnlyList<string> violations = CheckFixture("Fixture.AllowedType | the parser has no reporter in scope yet\n");

        Assert.IsFalse(violations.Any(static text => text.Contains("Fixture.AllowedType::", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
        Assert.IsTrue(violations.Any(static text => text.Contains("Fixture.Direct::ThrowDerived", StringComparison.Ordinal)), "Other sites are still flagged.");
    }

    [TestMethod]
    public void AllowList_EntryForAMethod_CoversOnlyThatMethod()
    {
        IReadOnlyList<string> violations = CheckFixture("Fixture.AllowedMethod::Allowed | the static entry point has no reporter yet\n");

        Assert.IsFalse(violations.Any(static text => text.Contains("Fixture.AllowedMethod::Allowed", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
        Assert.IsTrue(violations.Any(static text => text.Contains("Fixture.AllowedMethod::NotAllowed", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void AllowList_EntryThatCoversNoSite_IsReportedAsStale()
    {
        IReadOnlyList<string> violations = CheckFixture("# comment\n\nFixture.Gone::Method | the site was moved to a reporter\n");

        string stale = violations.Single(static text => text.Contains("matches no method", StringComparison.Ordinal));
        Assert.StartsWith(ThrowSiteScans.AllowListPath + ":3:", stale);
        Assert.Contains("Fixture.Gone::Method", stale);
    }

    [TestMethod]
    public void AllowList_EntryForASiteThatReports_IsReportedAsStale()
    {
        IReadOnlyList<string> violations = CheckFixture("Fixture.Reported | it reported all along\n");

        Assert.IsTrue(violations.Any(static text => text.Contains("matches no method", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("Fixture.AllowedType\n")]
    [DataRow("Fixture.AllowedType |   \n")]
    [DataRow(" | a reason without a site\n")]
    public void AllowList_EntryWithoutTypeOrReason_IsRejected(string text)
    {
        Assert.Throws<FormatException>(() => ThrowSiteScans.ParseAllowList(text));
    }

    [TestMethod]
    public void AllowList_CommentsAndBlankLines_AreSkippedAndLinesAreNumbered()
    {
        IReadOnlyList<ThrowSiteAllowEntry> entries = ThrowSiteScans.ParseAllowList("# header\n\nA.B | one\r\n  C.D::E | two  \n");

        Assert.HasCount(2, entries);
        Assert.AreEqual(new ThrowSiteAllowEntry("A.B", null, "one", 3), entries[0]);
        Assert.AreEqual(new ThrowSiteAllowEntry("C.D", "E", "two", 4), entries[1]);
    }
}
