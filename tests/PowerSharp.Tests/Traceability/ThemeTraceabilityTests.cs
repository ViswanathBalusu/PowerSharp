// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Traceability;

/// <summary>Every requirement row of chapter 08 is cited by a test (T08.11.01, TR-THM-001), except the rows listed here with the reason.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-THM-001")]
public sealed class ThemeTraceabilityTests
{
    private static readonly Dictionary<string, string> s_waived = new(StringComparer.Ordinal)
    {
        ["FR-THM-163"] = "ApplyDesign is not implemented yet.",
        ["FR-THM-180"] = "Checked by hand (verification M).",
        ["FR-THM-200"] = "No test of the theme fields of a deck description cites it yet.",
    };

    [TestMethod]
    public void EveryRow_IsCitedByATest_OrWaivedWithAReason()
    {
        string[] rows = SpecTraceability.Rows("08-themes-styles.md", "THM");

        Assert.IsGreaterThan(80, rows.Length);
        Assert.AreEqual(string.Empty, string.Join(' ', SpecTraceability.Uncited(rows).Where(static id => !s_waived.ContainsKey(id))));
        Assert.AreEqual(string.Empty, string.Join(' ', s_waived.Keys.Except(rows)), "A waived ID is no row of the chapter.");
        Assert.IsTrue(s_waived.Values.All(static reason => reason.Length > 0));
    }

    [TestMethod]
    public void AnUncitedRow_IsFound()
    {
        Assert.AreEqual("FR-THM-999", string.Join(' ', SpecTraceability.Uncited(["FR-THM-001", "FR-THM-999"])));
    }
}
