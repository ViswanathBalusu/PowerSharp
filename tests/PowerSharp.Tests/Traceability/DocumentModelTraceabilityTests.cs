// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Traceability;

/// <summary>Every requirement row of chapter 07 is cited by a test (T07.24.01, TR-DOM-001), except the rows listed here with the reason.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DOM-001")]
public sealed class DocumentModelTraceabilityTests
{
    private static readonly Dictionary<string, string> s_waived = new(StringComparer.Ordinal)
    {
        ["FR-DOM-267"] = "No test of preserved recorded show data exists yet.",
        ["IR-DOM-006"] = "Typed methods do not yet run through the operations engine.",
        ["SR-DOM-029"] = "No test of preserved designer metadata exists yet.",
        ["SR-DOM-056"] = "The unit of comment positions waits for TR-DOM-012.",
        ["SR-DOM-104"] = "No test of preserved recorded show data exists yet.",
    };

    [TestMethod]
    public void EveryRow_IsCitedByATest_OrWaivedWithAReason()
    {
        string[] rows = SpecTraceability.Rows("07-document-model.md", "DOM");

        Assert.IsGreaterThan(200, rows.Length);
        Assert.AreEqual(string.Empty, string.Join(' ', SpecTraceability.Uncited(rows).Where(static id => !s_waived.ContainsKey(id))));
        Assert.AreEqual(string.Empty, string.Join(' ', s_waived.Keys.Except(rows)), "A waived ID is no row of the chapter.");
        Assert.IsTrue(s_waived.Values.All(static reason => reason.Length > 0));
    }

    [TestMethod]
    public void AnUncitedRow_IsFound()
    {
        Assert.AreEqual("FR-DOM-999", string.Join(' ', SpecTraceability.Uncited(["FR-DOM-001", "FR-DOM-999"])));
    }
}
