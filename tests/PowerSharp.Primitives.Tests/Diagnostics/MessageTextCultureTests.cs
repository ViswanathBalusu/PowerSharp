// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// Culture independence of <see cref="MessageText"/> and <see cref="DiagnosticLocation"/> (FR-DIA-006). The culture is process-wide, so the
/// class does not run in parallel; it needs culture data and is inconclusive in the invariant run (FR-TST-008).
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-006")]
public sealed class MessageTextCultureTests
{
    [TestMethod]
    [DataRow("de-DE")]
    [DataRow("sv-SE")]
    [DataRow("ar-SA")]
    public void Format_UnderAnotherCulture_StaysInvariant(string cultureName)
    {
        TestGlobalization.RequireCultureData();
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

            Assert.AreEqual("-1234.5", MessageText.Invariant(-1234.5));
            Assert.AreEqual("-5", MessageText.Invariant(-5));
            Assert.AreEqual("part:-5:7", new DiagnosticLocation("part", Line: -5, Column: 7).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}
