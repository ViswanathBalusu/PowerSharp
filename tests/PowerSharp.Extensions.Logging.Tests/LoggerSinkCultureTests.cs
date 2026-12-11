// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Extensions.Logging.Tests;

/// <summary>
/// Culture independence of the logged text (FR-DIA-006, FR-DIA-020). The culture is process-wide, so the class does not run
/// in parallel; it needs culture data and is inconclusive in the invariant run (FR-TST-008).
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-020")]
public sealed class LoggerSinkCultureTests
{
    [TestMethod]
    [DataRow("de-DE")]
    [DataRow("sv-SE")]
    [DataRow("ar-SA")]
    public void Report_UnderAnotherCulture_FormatsTheLocationInvariantly(string cultureName)
    {
        TestGlobalization.RequireCultureData();
        var logger = new LoggerSinkTests.RecordingLogger();
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            new LoggerDiagnosticsSink(logger).Report(LoggerSinkTests.Make(location: new DiagnosticLocation("a.pptx", Line: -1234, Column: 5)));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }

        Assert.AreEqual("[a.pptx:-1234:5] A message.", logger.Entries.Single().Text);
    }
}
